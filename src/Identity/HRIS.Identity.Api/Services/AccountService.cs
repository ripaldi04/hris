using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks.Messaging;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Data;
using HRIS.Identity.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HRIS.Identity.Api.Services;

public class AccountTokenOptions
{
    public const string Section = "AccountTokens";

    /// <summary>Masa berlaku tautan undangan.</summary>
    [Range(1, 24 * 30)] public int InvitationHours { get; set; } = 72;

    /// <summary>Masa berlaku tautan lupa password.</summary>
    [Range(5, 24 * 60)] public int PasswordResetMinutes { get; set; } = 60;

    /// <summary>Jeda minimal antar permintaan lupa password untuk akun yang sama, supaya kotak masuk tidak dibanjiri.</summary>
    [Range(0, 3600)] public int ResetCooldownSeconds { get; set; } = 60;
}

public enum InviteOutcome
{
    /// <summary>Akun baru dibuat dan email undangan dikirim.</summary>
    Invited,

    /// <summary>Akun sudah ada tapi belum diaktifkan: undangan dikirim ulang, tautan lama tidak berlaku.</summary>
    Resent,

    /// <summary>Akun dengan email ini sudah aktif; tidak ada email yang dikirim.</summary>
    AlreadyActive,
}

public record InviteResult(InviteOutcome? Outcome, UserResponse? User, string? Error = null);

/// <summary>
/// Undangan akun dan lupa password. Keduanya memakai token sekali pakai yang dikirim lewat email
/// (event ke Notification service melalui outbox), lalu ditukar dengan password baru di <see cref="SetPasswordAsync"/>.
/// HR tidak pernah mengetahui password karyawan.
/// </summary>
public class AccountService(
    AppDbContext db,
    IPasswordHasher<User> hasher,
    AuthService auth,
    UserService users,
    IOptions<AccountTokenOptions> options,
    TimeProvider clock,
    ILogger<AccountService> logger,
    IAuditContext? auditContext = null)
{
    private AccountTokenOptions Opt => options.Value;

    public async Task<InviteResult> InviteAsync(InviteUserRequest req, string invitedByName, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, ct);

        InviteOutcome outcome;
        if (user is null)
        {
            var employeeRole = await db.Roles.SingleAsync(r => r.Name == Roles.Employee, ct);
            user = new User { Email = email, FullName = req.FullName.Trim(), CreatedAt = now };
            user.UserRoles.Add(new UserRole { Role = employeeRole });
            db.Users.Add(user);
            outcome = InviteOutcome.Invited;
        }
        else if (user.ActivatedAt is not null)
        {
            return new InviteResult(InviteOutcome.AlreadyActive, await users.GetAsync(user.Id, ct));
        }
        else if (!user.IsActive)
        {
            return new InviteResult(null, null, "Akun ini sedang nonaktif. Aktifkan dulu sebelum mengirim undangan.");
        }
        else
        {
            outcome = InviteOutcome.Resent;
        }

        var (token, expires) = await IssueTokenAsync(user, AccountTokenPurpose.Invitation, TimeSpan.FromHours(Opt.InvitationHours), now, ct);
        db.AddEvent(EventNames.UserInvited, new UserInvited(user.Id, user.Email, user.FullName, token, expires, invitedByName), now);
        var actor = auditContext?.Actor is { Id: not null } a ? a : new AuditActor(null, invitedByName);
        db.AddAudit("identity", AuditActions.UserInvited, actor, "User", user.Id.ToString(), user.FullName,
            outcome == InviteOutcome.Invited
                ? $"Mengundang {user.FullName} ({user.Email}) untuk membuat akun"
                : $"Mengirim ulang undangan akun ke {user.FullName} ({user.Email})",
            now);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Undangan akun {Outcome} untuk user {UserId}", outcome, user.Id);
        return new InviteResult(outcome, await users.GetAsync(user.Id, ct));
    }

    /// <summary>
    /// Mengirim tautan reset password bila email terdaftar, aktif, dan sudah pernah diaktifkan.
    /// Pemanggil selalu mendapat jawaban yang sama supaya tidak bisa dipakai menebak email yang terdaftar.
    /// </summary>
    public async Task RequestPasswordResetAsync(string email, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var normalized = email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == normalized, ct);
        if (user is null || !user.IsActive || user.ActivatedAt is null)
            return;

        var cooldownStart = now.AddSeconds(-Opt.ResetCooldownSeconds);
        if (await db.AccountTokens.AnyAsync(t => t.UserId == user.Id && t.Purpose == AccountTokenPurpose.PasswordReset && t.CreatedAt > cooldownStart, ct))
            return;

        var (token, expires) = await IssueTokenAsync(user, AccountTokenPurpose.PasswordReset, TimeSpan.FromMinutes(Opt.PasswordResetMinutes), now, ct);
        db.AddEvent(EventNames.PasswordResetRequested, new PasswordResetRequested(user.Id, user.Email, user.FullName, token, expires), now);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Tautan reset password dibuat untuk user {UserId}", user.Id);
    }

    /// <summary>Data singkat pemilik token, untuk ditampilkan di halaman buat password. Null bila token tidak berlaku.</summary>
    public async Task<TokenInfoResponse?> CheckTokenAsync(string token, CancellationToken ct = default)
    {
        var stored = await FindUsableAsync(token, ct);
        return stored is null
            ? null
            : new TokenInfoResponse(stored.User.Email, stored.User.FullName, stored.Purpose.ToString(), stored.ExpiresAt);
    }

    /// <summary>
    /// Menukar token dengan password baru. Token dan semua token lain milik user itu tidak berlaku lagi,
    /// dan semua sesi login yang ada dicabut.
    /// </summary>
    public async Task<bool> SetPasswordAsync(string token, string newPassword, CancellationToken ct = default)
    {
        var stored = await FindUsableAsync(token, ct);
        if (stored is null)
            return false;

        var now = clock.GetUtcNow().UtcDateTime;
        var user = stored.User;
        var firstTime = user.ActivatedAt is null;
        user.PasswordHash = hasher.HashPassword(user, newPassword);
        user.ActivatedAt ??= now;

        // Pelakunya pemilik akun sendiri (lewat tautan di email), bukan HR.
        db.AddAudit("identity", AuditActions.PasswordSet, new AuditActor(user.Id, user.FullName), "User", user.Id.ToString(), user.FullName,
            stored.Purpose == AccountTokenPurpose.Invitation || firstTime
                ? $"Mengaktifkan akun {user.Email} lewat tautan undangan"
                : $"Mengganti password akun {user.Email} lewat tautan lupa password; semua sesi login dicabut",
            now);

        var open = await db.AccountTokens.Where(t => t.UserId == user.Id && t.UsedAt == null).ToListAsync(ct);
        foreach (var t in open)
            t.UsedAt = now;

        await db.SaveChangesAsync(ct);
        await auth.RevokeAllAsync(user.Id, now, ct);
        logger.LogInformation("Password dibuat lewat token {Purpose} untuk user {UserId}", stored.Purpose, user.Id);
        return true;
    }

    private async Task<AccountToken?> FindUsableAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        var now = clock.GetUtcNow().UtcDateTime;
        var hash = TokenService.Hash(token.Trim());
        var stored = await db.AccountTokens.Include(t => t.User).SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        return stored is not null && stored.IsUsable(now) && stored.User.IsActive ? stored : null;
    }

    /// <summary>Membuat token baru; token lama dengan tujuan yang sama dibatalkan supaya hanya tautan terbaru yang berlaku.</summary>
    private async Task<(string Token, DateTime ExpiresAt)> IssueTokenAsync(
        User user, AccountTokenPurpose purpose, TimeSpan lifetime, DateTime now, CancellationToken ct)
    {
        if (db.Entry(user).State != EntityState.Added)
        {
            var previous = await db.AccountTokens
                .Where(t => t.UserId == user.Id && t.Purpose == purpose && t.UsedAt == null)
                .ToListAsync(ct);
            foreach (var t in previous)
                t.UsedAt = now;
        }

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var expires = now.Add(lifetime);
        db.AccountTokens.Add(new AccountToken
        {
            User = user,
            Purpose = purpose,
            TokenHash = TokenService.Hash(token),
            CreatedAt = now,
            ExpiresAt = expires,
        });
        return (token, expires);
    }
}
