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

public record UserResponse(
    Guid Id,
    string Email,
    string FullName,
    bool IsActive,
    string[] Roles,
    DateTime CreatedAt);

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
