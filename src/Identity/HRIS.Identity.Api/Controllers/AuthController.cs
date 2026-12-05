using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Identity.Api.Controllers;

[ApiController]
[Route("auth")]
public class AuthController(AuthService auth, UserService users) : ControllerBase
{
    /// <summary>Login dengan email dan password. Mengembalikan access token dan refresh token.</summary>
    [HttpPost("login")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest req, CancellationToken ct)
    {
        var tokens = await auth.LoginAsync(req.Email, req.Password, ct);
        return tokens is null
            ? Problem(statusCode: 401, title: "Email atau password salah.")
            : Ok(tokens);
    }

    /// <summary>Menukar refresh token dengan pasangan token baru. Refresh token lama tidak bisa dipakai lagi.</summary>
    [HttpPost("refresh")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(RefreshRequest req, CancellationToken ct)
    {
        var tokens = await auth.RefreshAsync(req.RefreshToken, ct);
        return tokens is null
            ? Problem(statusCode: 401, title: "Refresh token tidak valid atau sudah kedaluwarsa.")
            : Ok(tokens);
    }

    /// <summary>Mencabut refresh token (logout).</summary>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(RefreshRequest req, CancellationToken ct)
    {
        await auth.LogoutAsync(req.RefreshToken, ct);
        return NoContent();
    }

    /// <summary>Data user yang sedang login.</summary>
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(sub, out var id))
            return Unauthorized();

        var user = await users.GetAsync(id, ct);
        return user is null ? Unauthorized() : Ok(user);
    }
}
