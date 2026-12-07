using System.ComponentModel.DataAnnotations;

namespace HRIS.Identity.Api.Contracts;

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

public record RefreshRequest([Required] string RefreshToken);

public record TokenResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt);

public record CreateUserRequest(
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MaxLength(150)] string FullName,
    [Required, MinLength(8), MaxLength(128)] string Password,
    string[]? Roles);

public record SetRolesRequest([Required] string[] Roles);

public record SetActiveRequest(bool IsActive);

/// <param name="ActivatedAt">Kapan user membuat password sendiri. Null = undangan belum diterima.</param>
public record UserResponse(
    Guid Id,
    string Email,
    string FullName,
    bool IsActive,
    string[] Roles,
    DateTime CreatedAt,
    DateTime? ActivatedAt);

/// <summary>Undang karyawan: akun dibuat tanpa password, lalu tautan untuk membuat password dikirim ke email.</summary>
public record InviteUserRequest(
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MaxLength(150)] string FullName);

/// <param name="Outcome">Invited (akun baru), Resent (undangan dikirim ulang), atau AlreadyActive (akun sudah aktif, tidak ada email).</param>
public record InviteResponse(UserResponse User, string Outcome);

public record ForgotPasswordRequest([Required, EmailAddress, MaxLength(256)] string Email);

public record TokenCheckRequest([Required, MaxLength(200)] string Token);

/// <param name="Purpose">Invitation atau PasswordReset.</param>
public record TokenInfoResponse(string Email, string FullName, string Purpose, DateTime ExpiresAt);

public record SetPasswordRequest(
    [Required, MaxLength(200)] string Token,
    [Required, MinLength(8), MaxLength(128)] string NewPassword);

/// <summary>Jawaban login bila MFA aktif: masukkan kode di POST /auth/mfa/verify.</summary>
public record MfaChallengeResponse(bool MfaRequired, string MfaToken, DateTime MfaTokenExpiresAt);

public record MfaVerifyRequest([Required] string MfaToken, [Required, MaxLength(20)] string Code);

public record MfaCodeRequest([Required, MaxLength(20)] string Code);

public record MfaDisableRequest([Required] string Password, [Required, MaxLength(20)] string Code);

public record MfaStatusResponse(bool Enabled, int RecoveryCodesLeft);

/// <param name="Secret">Rahasia Base32 untuk dimasukkan manual bila QR tidak bisa dipindai.</param>
/// <param name="OtpAuthUri">Isi QR code (otpauth://...).</param>
public record MfaSetupResponse(string Secret, string OtpAuthUri);

/// <param name="RecoveryCodes">Kode cadangan sekali pakai. Hanya ditampilkan sekali.</param>
public record MfaEnableResponse(string[] RecoveryCodes);

/// <summary>Satu percobaan login.</summary>
/// <param name="FullName">Nama pemilik akun; null bila email yang dicoba tidak terdaftar.</param>
/// <param name="FailureReason">
/// Null bila berhasil. Selain itu: unknown-account, wrong-password, not-activated, inactive, mfa-failed, mfa-locked.
/// </param>
public record LoginAttemptResponse(
    Guid Id,
    Guid? UserId,
    string Email,
    string? FullName,
    bool Succeeded,
    string? FailureReason,
    bool UsedMfa,
    string? IpAddress,
    string? UserAgent,
    DateTime OccurredAt);

/// <summary>Filter riwayat login untuk Admin. Waktu dalam UTC; <c>To</c> eksklusif.</summary>
public record LoginHistoryQuery(
    string? Search = null,
    Guid? UserId = null,
    bool? Succeeded = null,
    DateTime? From = null,
    DateTime? To = null,
    int Page = 1,
    int PageSize = 25);

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}
