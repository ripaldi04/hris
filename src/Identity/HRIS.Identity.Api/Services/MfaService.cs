using System.Security.Cryptography;
using HRIS.BuildingBlocks.Audit;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Data;
using HRIS.Identity.Api.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Identity.Api.Services;

/// <summary>Hasil operasi MFA. Status mengikuti kode HTTP yang dikirim controller.</summary>
public record MfaResult<T>(T? Value, int Status = StatusCodes.Status200OK, string? Error = null)
{
    public bool Ok => Status == StatusCodes.Status200OK;
    public static MfaResult<T> Success(T value) => new(value);
    public static MfaResult<T> Fail(int status, string error) => new(default, status, error);
}

/// <summary>
/// Verifikasi dua langkah dengan aplikasi authenticator (TOTP) dan kode cadangan.
/// <list type="bullet">
/// <item>Rahasia TOTP dienkripsi dengan Data Protection sebelum disimpan.</item>
/// <item>Setiap kode TOTP hanya bisa dipakai sekali.</item>
/// <item>Setelah <see cref="MaxFailedAttempts"/> kode salah, verifikasi dikunci <see cref="LockMinutes"/> menit.</item>
/// </list>
/// </summary>
public class MfaService(
    AppDbContext db,
    AuthService auth,
    TokenService tokens,
    IPasswordHasher<User> hasher,
    IDataProtectionProvider protection,
    TimeProvider clock,
    IAuditContext? auditContext = null)
{
    private AuditActor Self(User user) => new(user.Id, user.FullName);

    public const string Issuer = "HRIS";
    public const int RecoveryCodeCount = 8;
    public const int MaxFailedAttempts = 5;
    public const int LockMinutes = 5;

    private readonly IDataProtector _protector = protection.CreateProtector("HRIS.Identity.Mfa.v1");

    private DateTimeOffset Now => clock.GetUtcNow();

    public async Task<MfaStatusResponse?> StatusAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return null;
        var left = await db.RecoveryCodes.CountAsync(c => c.UserId == userId && c.UsedAt == null, ct);
        return new MfaStatusResponse(user.MfaEnabled, user.MfaEnabled ? left : 0);
    }

    /// <summary>Langkah 1: buat rahasia baru. MFA belum aktif sampai kode pertama dikonfirmasi.</summary>
    public async Task<MfaResult<MfaSetupResponse>> SetupAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return MfaResult<MfaSetupResponse>.Fail(404, "User tidak ditemukan.");
        if (user.MfaEnabled) return MfaResult<MfaSetupResponse>.Fail(409, "MFA sudah aktif. Nonaktifkan dulu untuk mengganti perangkat.");

        var secret = Totp.GenerateSecret();
        user.MfaPendingSecret = _protector.Protect(secret);
        await db.SaveChangesAsync(ct);
        return MfaResult<MfaSetupResponse>.Success(new MfaSetupResponse(secret, Totp.OtpAuthUri(Issuer, user.Email, secret)));
    }

    /// <summary>Langkah 2: konfirmasi dengan kode dari aplikasi. Mengembalikan kode cadangan (hanya sekali ditampilkan).</summary>
    public async Task<MfaResult<MfaEnableResponse>> EnableAsync(Guid userId, string code, CancellationToken ct = default)
    {
        var user = await db.Users.Include(u => u.RecoveryCodes).SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return MfaResult<MfaEnableResponse>.Fail(404, "User tidak ditemukan.");
        if (user.MfaEnabled) return MfaResult<MfaEnableResponse>.Fail(409, "MFA sudah aktif.");
        if (user.MfaPendingSecret is null) return MfaResult<MfaEnableResponse>.Fail(400, "Mulai pengaturan MFA dulu.");

        var secret = _protector.Unprotect(user.MfaPendingSecret);
        var step = Totp.Verify(secret, Normalize(code), Now, lastUsedStep: 0);
        if (step is null) return MfaResult<MfaEnableResponse>.Fail(400, "Kode salah. Pastikan jam di HP sudah benar lalu coba kode berikutnya.");

        user.MfaEnabled = true;
        user.MfaSecret = user.MfaPendingSecret;
        user.MfaPendingSecret = null;
        user.MfaLastUsedStep = step.Value;
        user.MfaFailedAttempts = 0;
        user.MfaLockedUntil = null;
        var codes = ReplaceRecoveryCodes(user);
        db.AddAudit("identity", AuditActions.MfaEnabled, Self(user), "User", user.Id.ToString(), user.FullName,
            $"Mengaktifkan verifikasi dua langkah untuk akun {user.Email}", Now.UtcDateTime,
            new AuditChanges().Flag("Verifikasi dua langkah", false, true));
        await db.SaveChangesAsync(ct);
        return MfaResult<MfaEnableResponse>.Success(new MfaEnableResponse(codes));
    }

    /// <summary>Membuat ulang kode cadangan. Kode lama tidak berlaku lagi.</summary>
    public async Task<MfaResult<MfaEnableResponse>> RegenerateRecoveryCodesAsync(Guid userId, string code, CancellationToken ct = default)
    {
        var user = await db.Users.Include(u => u.RecoveryCodes).SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.MfaEnabled) return MfaResult<MfaEnableResponse>.Fail(400, "MFA belum aktif.");

        var check = CheckCode(user, code);
        if (check is not null) { await db.SaveChangesAsync(ct); return MfaResult<MfaEnableResponse>.Fail(check.Value.Status, check.Value.Error); }

        var codes = ReplaceRecoveryCodes(user);
        await db.SaveChangesAsync(ct);
        return MfaResult<MfaEnableResponse>.Success(new MfaEnableResponse(codes));
    }

    /// <summary>Menonaktifkan MFA. Butuh password dan kode (TOTP atau cadangan).</summary>
    public async Task<MfaResult<bool>> DisableAsync(Guid userId, string password, string code, CancellationToken ct = default)
    {
        var user = await db.Users.Include(u => u.RecoveryCodes).SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.MfaEnabled) return MfaResult<bool>.Fail(400, "MFA belum aktif.");
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
            return MfaResult<bool>.Fail(400, "Password salah.");

        var check = CheckCode(user, code);
        if (check is not null) { await db.SaveChangesAsync(ct); return MfaResult<bool>.Fail(check.Value.Status, check.Value.Error); }

        TurnOff(user);
        db.AddAudit("identity", AuditActions.MfaDisabled, Self(user), "User", user.Id.ToString(), user.FullName,
            $"Menonaktifkan verifikasi dua langkah untuk akun {user.Email}", Now.UtcDateTime,
            new AuditChanges().Flag("Verifikasi dua langkah", true, false));
        await db.SaveChangesAsync(ct);
        return MfaResult<bool>.Success(true);
    }

    /// <summary>Admin mereset MFA user (misalnya HP hilang dan kode cadangan habis). Semua sesi user dicabut.</summary>
    public async Task<bool> ResetAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.Include(u => u.RecoveryCodes).SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return false;
        var wasEnabled = user.MfaEnabled;
        TurnOff(user);
        db.AddAudit("identity", AuditActions.UserMfaReset, auditContext?.Actor ?? AuditActor.System, "User", user.Id.ToString(), user.FullName,
            $"Mereset verifikasi dua langkah akun {user.Email}; semua sesi login dicabut", Now.UtcDateTime,
            new AuditChanges().Flag("Verifikasi dua langkah", wasEnabled, false));
        await db.SaveChangesAsync(ct);
        await auth.RevokeAllAsync(userId, Now.UtcDateTime, ct);
        return true;
    }

    /// <summary>Langkah kedua login: tukar token MFA + kode dengan access token dan refresh token.</summary>
    public async Task<MfaResult<TokenResponse>> VerifyLoginAsync(string mfaToken, string code, CancellationToken ct = default)
    {
        var userId = tokens.ReadMfaToken(mfaToken);
        if (userId is null) return MfaResult<TokenResponse>.Fail(401, "Sesi verifikasi sudah habis. Silakan login lagi.");

        var user = await db.Users
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .Include(u => u.RecoveryCodes)
            .SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.IsActive || !user.MfaEnabled)
            return MfaResult<TokenResponse>.Fail(401, "Sesi verifikasi sudah habis. Silakan login lagi.");

        var check = CheckCode(user, code);
        if (check is not null)
        {
            auth.History.Record(user, user.Email, succeeded: false,
                check.Value.Status == StatusCodes.Status429TooManyRequests ? LoginFailureReasons.MfaLocked : LoginFailureReasons.MfaFailed,
                usedMfa: true);
            await db.SaveChangesAsync(ct);
            return MfaResult<TokenResponse>.Fail(check.Value.Status, check.Value.Error);
        }

        auth.History.Record(user, user.Email, succeeded: true, usedMfa: true);
        return MfaResult<TokenResponse>.Success(await auth.IssueTokensAsync(user, ct));
    }

    /// <summary>
    /// Memeriksa kode TOTP (6 digit) atau kode cadangan, termasuk penguncian setelah terlalu banyak salah.
    /// Perubahan pada user belum disimpan.
    /// </summary>
    /// <returns>Null bila kode benar; selain itu status dan pesan error.</returns>
    private (int Status, string Error)? CheckCode(User user, string code)
    {
        var now = Now.UtcDateTime;
        if (user.MfaLockedUntil > now)
            return (429, $"Terlalu banyak kode salah. Coba lagi setelah {LockMinutes} menit.");

        var normalized = Normalize(code);
        var ok = false;
        if (normalized.Length == Totp.Digits)
        {
            var step = Totp.Verify(_protector.Unprotect(user.MfaSecret!), normalized, Now, user.MfaLastUsedStep);
            if (step is not null)
            {
                user.MfaLastUsedStep = step.Value;
                ok = true;
            }
        }
        else
        {
            var hash = TokenService.Hash(normalized);
            var recovery = user.RecoveryCodes.SingleOrDefault(c => c.CodeHash == hash && c.UsedAt == null);
            if (recovery is not null)
            {
                recovery.UsedAt = now;
                ok = true;
            }
        }

        if (ok)
        {
            user.MfaFailedAttempts = 0;
            user.MfaLockedUntil = null;
            return null;
        }

        user.MfaFailedAttempts++;
        if (user.MfaFailedAttempts >= MaxFailedAttempts)
        {
            user.MfaFailedAttempts = 0;
            user.MfaLockedUntil = now.AddMinutes(LockMinutes);
            return (429, $"Terlalu banyak kode salah. Coba lagi setelah {LockMinutes} menit.");
        }
        return (400, "Kode salah.");
    }

    private string[] ReplaceRecoveryCodes(User user)
    {
        db.RecoveryCodes.RemoveRange(user.RecoveryCodes);
        user.RecoveryCodes.Clear();

        var codes = new string[RecoveryCodeCount];
        for (var i = 0; i < codes.Length; i++)
        {
            var raw = Totp.Base32Encode(RandomNumberGenerator.GetBytes(5)) + Totp.Base32Encode(RandomNumberGenerator.GetBytes(5)); // 16 karakter
            codes[i] = $"{raw[..5]}-{raw[5..10]}";
            var entity = new MfaRecoveryCode { UserId = user.Id, CodeHash = TokenService.Hash(Normalize(codes[i])) };
            db.RecoveryCodes.Add(entity); // EF juga memasukkannya ke user.RecoveryCodes
        }
        return codes;
    }

    private void TurnOff(User user)
    {
        user.MfaEnabled = false;
        user.MfaSecret = null;
        user.MfaPendingSecret = null;
        user.MfaLastUsedStep = 0;
        user.MfaFailedAttempts = 0;
        user.MfaLockedUntil = null;
        db.RecoveryCodes.RemoveRange(user.RecoveryCodes);
    }

    /// <summary>Spasi dan tanda hubung diabaikan; huruf dijadikan kapital.</summary>
    private static string Normalize(string code) =>
        new(code.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}
