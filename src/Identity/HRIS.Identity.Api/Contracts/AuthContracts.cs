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
