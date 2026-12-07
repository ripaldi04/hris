namespace HRIS.Identity.Api.Domain;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Kapan user pertama kali membuat password sendiri. Null berarti akun undangan yang belum diaktifkan
    /// (belum punya password, jadi belum bisa login).
    /// </summary>
    public DateTime? ActivatedAt { get; set; }

    // MFA (TOTP). Rahasia disimpan terenkripsi dengan ASP.NET Core Data Protection.
    public bool MfaEnabled { get; set; }
    public string? MfaSecret { get; set; }

    /// <summary>Rahasia yang sedang disiapkan, belum dikonfirmasi dengan kode pertama.</summary>
    public string? MfaPendingSecret { get; set; }

    /// <summary>Periode TOTP terakhir yang dipakai, supaya kode yang sama tidak bisa dipakai lagi.</summary>
    public long MfaLastUsedStep { get; set; }
    public int MfaFailedAttempts { get; set; }
    public DateTime? MfaLockedUntil { get; set; }

    public List<UserRole> UserRoles { get; set; } = new();
    public List<RefreshToken> RefreshTokens { get; set; } = new();
    public List<MfaRecoveryCode> RecoveryCodes { get; set; } = new();
    public List<AccountToken> AccountTokens { get; set; } = new();
}

/// <summary>Kode cadangan sekali pakai bila HP hilang. Disimpan sebagai hash SHA-256.</summary>
public class MfaRecoveryCode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string CodeHash { get; set; } = string.Empty;
    public DateTime? UsedAt { get; set; }
}
