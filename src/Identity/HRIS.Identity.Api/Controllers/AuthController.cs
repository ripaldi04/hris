using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Identity.Api.Controllers;

/// <summary>Login, refresh token, logout, MFA, aktivasi akun, dan lupa password.</summary>
[ApiController]
[Route("auth")]
public class AuthController(AuthService auth, UserService users, MfaService mfa, AccountService accounts, LoginHistory history) : ControllerBase
{
    /// <summary>Login dengan email dan password.</summary>
    /// <remarks>
    /// Tanpa MFA: mengembalikan access token dan refresh token.
    /// Dengan MFA: mengembalikan <c>mfaRequired: true</c> dan <c>mfaToken</c> (berlaku 5 menit)
    /// yang ditukar di <c>POST /auth/mfa/verify</c> bersama kode dari aplikasi authenticator.
    /// </remarks>
    [HttpPost("login")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<MfaChallengeResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest req, CancellationToken ct)
    {
        var result = await auth.LoginAsync(req.Email, req.Password, ct);
        if (result is null)
            return Problem(statusCode: 401, title: "Email atau password salah.");
        if (result.MfaRequired)
            return Accepted(new MfaChallengeResponse(true, result.MfaToken!, result.MfaTokenExpiresAt!.Value));
        return Ok(result.Tokens);
    }

    /// <summary>Langkah kedua login bila MFA aktif: kode 6 digit dari aplikasi, atau kode cadangan.</summary>
    [HttpPost("mfa/verify")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> VerifyMfa(MfaVerifyRequest req, CancellationToken ct) =>
        From(await mfa.VerifyLoginAsync(req.MfaToken, req.Code, ct));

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

    /// <summary>Lupa password: mengirim tautan reset ke email bila terdaftar.</summary>
    /// <remarks>Jawabannya selalu 202, baik email terdaftar maupun tidak, supaya tidak bisa dipakai menebak email.</remarks>
    [HttpPost("password/forgot")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest req, CancellationToken ct)
    {
        await accounts.RequestPasswordResetAsync(req.Email, ct);
        return Accepted();
    }

    /// <summary>Memeriksa token dari tautan undangan atau reset password sebelum form password ditampilkan.</summary>
    [HttpPost("password/check")]
    [ProducesResponseType<TokenInfoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CheckToken(TokenCheckRequest req, CancellationToken ct) =>
        await accounts.CheckTokenAsync(req.Token, ct) is { } info
            ? Ok(info)
            : Problem(statusCode: 400, title: InvalidTokenMessage);

    /// <summary>Membuat password dengan token dari email (undangan atau reset). Token hanya bisa dipakai sekali.</summary>
    [HttpPost("password/set")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SetPassword(SetPasswordRequest req, CancellationToken ct) =>
        await accounts.SetPasswordAsync(req.Token, req.NewPassword, ct)
            ? NoContent()
            : Problem(statusCode: 400, title: InvalidTokenMessage);

    private const string InvalidTokenMessage = "Tautan tidak valid, sudah dipakai, atau sudah kedaluwarsa.";

    /// <summary>Data user yang sedang login.</summary>
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        if (CurrentUserId is not { } id) return Unauthorized();
        var user = await users.GetAsync(id, ct);
        return user is null ? Unauthorized() : Ok(user);
    }

    /// <summary>Riwayat login akun sendiri (terbaru dulu), untuk memeriksa apakah ada login yang tidak dikenal.</summary>
    [Authorize]
    [HttpGet("logins")]
    [ProducesResponseType<List<LoginAttemptResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MyLogins([FromQuery] int take, CancellationToken ct) =>
        CurrentUserId is { } id ? Ok(await history.MineAsync(id, take <= 0 ? 20 : take, ct)) : Unauthorized();

    /// <summary>Status MFA akun sendiri.</summary>
    [Authorize]
    [HttpGet("mfa")]
    [ProducesResponseType<MfaStatusResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MfaStatus(CancellationToken ct) =>
        CurrentUserId is { } id && await mfa.StatusAsync(id, ct) is { } s ? Ok(s) : Unauthorized();

    /// <summary>Mulai mengaktifkan MFA: rahasia baru dan alamat otpauth:// untuk QR code.</summary>
    [Authorize]
    [HttpPost("mfa/setup")]
    [ProducesResponseType<MfaSetupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> MfaSetup(CancellationToken ct) =>
        CurrentUserId is { } id ? From(await mfa.SetupAsync(id, ct)) : Unauthorized();

    /// <summary>Konfirmasi MFA dengan kode pertama dari aplikasi. Mengembalikan kode cadangan.</summary>
    [Authorize]
    [HttpPost("mfa/enable")]
    [ProducesResponseType<MfaEnableResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> MfaEnable(MfaCodeRequest req, CancellationToken ct) =>
        CurrentUserId is { } id ? From(await mfa.EnableAsync(id, req.Code, ct)) : Unauthorized();

    /// <summary>Membuat ulang kode cadangan (kode lama tidak berlaku).</summary>
    [Authorize]
    [HttpPost("mfa/recovery-codes")]
    [ProducesResponseType<MfaEnableResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MfaRecoveryCodes(MfaCodeRequest req, CancellationToken ct) =>
        CurrentUserId is { } id ? From(await mfa.RegenerateRecoveryCodesAsync(id, req.Code, ct)) : Unauthorized();

    /// <summary>Menonaktifkan MFA. Butuh password dan kode.</summary>
    [Authorize]
    [HttpPost("mfa/disable")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> MfaDisable(MfaDisableRequest req, CancellationToken ct)
    {
        if (CurrentUserId is not { } id) return Unauthorized();
        var r = await mfa.DisableAsync(id, req.Password, req.Code, ct);
        return r.Ok ? NoContent() : Problem(statusCode: r.Status, title: r.Error);
    }

    private Guid? CurrentUserId =>
        Guid.TryParse(User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;

    private IActionResult From<T>(MfaResult<T> r) => r.Ok ? Ok(r.Value) : Problem(statusCode: r.Status, title: r.Error);
}
