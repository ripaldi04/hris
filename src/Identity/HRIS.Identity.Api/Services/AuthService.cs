using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Data;
using HRIS.Identity.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Identity.Api.Services;

/// <summary>Hasil login: token, atau tantangan MFA bila user mengaktifkan MFA.</summary>
public record LoginResult(TokenResponse? Tokens, string? MfaToken = null, DateTime? MfaTokenExpiresAt = null)
{
    public bool MfaRequired => MfaToken is not null;
}

public class AuthService(
    AppDbContext db,
    TokenService tokens,
    IPasswordHasher<User> hasher,
    TimeProvider clock,
    LoginHistory? history = null)
{
    // Dipakai saat email tidak ditemukan, supaya waktu respons sama dengan password salah.
    private static readonly string DummyHash =
        new PasswordHasher<User>().HashPassword(new User(), "dummy-password-untuk-timing");

    /// <summary>Pencatat riwayat login (dipakai juga oleh <see cref="MfaService"/>).</summary>
    public LoginHistory History { get; } = history ?? new LoginHistory(db, clock);

    /// <returns>
    /// Null bila email/password salah atau user nonaktif. Bila MFA aktif, berisi token MFA
    /// (bukan access token); kode MFA diperiksa di <see cref="MfaService.VerifyLoginAsync"/>.
    /// Setiap hasil akhir dicatat di riwayat login; bila MFA aktif, catatannya dibuat setelah kode diperiksa.
    /// </returns>
    public async Task<LoginResult?> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var user = await db.Users
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .SingleOrDefaultAsync(u => u.Email == normalized, ct);

        // Akun undangan yang belum membuat password juga tidak bisa login.
        if (user is null || string.IsNullOrEmpty(user.PasswordHash))
        {
            hasher.VerifyHashedPassword(new User(), DummyHash, password);
            await FailAsync(user, normalized, user is null ? LoginFailureReasons.UnknownAccount : LoginFailureReasons.NotActivated, ct);
            return null;
        }

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed)
        {
            await FailAsync(user, normalized, LoginFailureReasons.WrongPassword, ct);
            return null;
        }
        if (!user.IsActive)
        {
            await FailAsync(user, normalized, LoginFailureReasons.Inactive, ct);
            return null;
        }

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = hasher.HashPassword(user, password);

        if (user.MfaEnabled)
        {
            await db.SaveChangesAsync(ct);
            var (mfaToken, expires) = tokens.CreateMfaToken(user);
            return new LoginResult(null, mfaToken, expires);
        }

        History.Record(user, user.Email, succeeded: true);
        return new LoginResult(await IssueTokensAsync(user, ct));
    }

    private async Task FailAsync(User? user, string email, string reason, CancellationToken ct)
    {
        History.Record(user, email, succeeded: false, reason);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Menukar refresh token dengan pasangan token baru. Token lama langsung dicabut.
    /// Jika token yang sudah pernah ditukar dipakai lagi, semua sesi user itu dicabut
    /// karena kemungkinan token tersebut dicuri.
    /// </summary>
    public async Task<TokenResponse?> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = TokenService.Hash(refreshToken);

        var stored = await db.RefreshTokens
            .Include(t => t.User).ThenInclude(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .SingleOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is null)
            return null;

        if (!stored.IsActive(now))
        {
            if (stored.ReplacedByTokenHash is not null)
                await RevokeAllAsync(stored.UserId, now, ct);
            return null;
        }

        if (!stored.User.IsActive)
            return null;

        var response = await IssueTokensAsync(stored.User, ct, saveChanges: false);
        stored.RevokedAt = now;
        stored.ReplacedByTokenHash = TokenService.Hash(response.RefreshToken);
        await db.SaveChangesAsync(ct);
        return response;
    }

    /// <summary>Mencabut satu refresh token. Tidak memberi tahu apakah token itu ada.</summary>
    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = TokenService.Hash(refreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is { RevokedAt: null })
        {
            stored.RevokedAt = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task RevokeAllAsync(Guid userId, DateTime now, CancellationToken ct = default)
    {
        var active = await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var t in active)
            t.RevokedAt = now;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Membuat access token dan refresh token. User harus sudah memuat UserRoles.Role.</summary>
    public async Task<TokenResponse> IssueTokensAsync(User user, CancellationToken ct, bool saveChanges = true)
    {
        var roles = user.UserRoles.Select(ur => ur.Role.Name).ToArray();
        var (access, accessExp) = tokens.CreateAccessToken(user, roles);
        var (refresh, refreshHash, refreshExp) = tokens.CreateRefreshToken();

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            ExpiresAt = refreshExp,
        });

        if (saveChanges)
            await db.SaveChangesAsync(ct);

        return new TokenResponse(access, accessExp, refresh, refreshExp);
    }
}
