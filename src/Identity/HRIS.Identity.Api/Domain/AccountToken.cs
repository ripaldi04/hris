namespace HRIS.Identity.Api.Domain;

public enum AccountTokenPurpose
{
    /// <summary>Undangan akun baru: karyawan membuat password pertamanya.</summary>
    Invitation = 1,

    /// <summary>Lupa password: karyawan membuat password baru.</summary>
    PasswordReset = 2,
}

/// <summary>
/// Token sekali pakai yang dikirim lewat email (tautan undangan atau reset password).
/// Yang disimpan hanya hash SHA-256-nya; nilai aslinya hanya ada di email.
/// </summary>
public class AccountToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public AccountTokenPurpose Purpose { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    /// <summary>Terisi saat token dipakai, atau saat dibatalkan karena ada token yang lebih baru.</summary>
    public DateTime? UsedAt { get; set; }

    public bool IsUsable(DateTime now) => UsedAt is null && ExpiresAt > now;
}
