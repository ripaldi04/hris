using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace HRIS.Web.Infrastructure;

/// <summary>
/// Menyimpan token dari Identity API di dalam cookie login (terenkripsi oleh ASP.NET Core),
/// dan membangun identitas user dari isi access token.
/// </summary>
public static class AuthSession
{
    public const string AccessToken = "access_token";
    public const string RefreshToken = "refresh_token";
    public const string ExpiresAt = "expires_at";

    public static ClaimsPrincipal CreatePrincipal(string accessToken)
    {
        // Token diterima langsung dari Identity API, jadi cukup dibaca isinya.
        // Validasi tanda tangan tetap dilakukan oleh setiap API saat token dipakai.
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        var keep = new[] { "sub", "name", "email", "role" };
        var claims = jwt.Claims.Where(c => keep.Contains(c.Type)).Select(c => new Claim(c.Type, c.Value));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme, "name", "role");
        return new ClaimsPrincipal(identity);
    }

    public static AuthenticationProperties CreateProperties(TokenResponse tokens, bool persistent)
    {
        var props = new AuthenticationProperties
        {
            IsPersistent = persistent,
            ExpiresUtc = DateTime.SpecifyKind(tokens.RefreshTokenExpiresAt, DateTimeKind.Utc),
            AllowRefresh = false,
        };
        props.StoreTokens(
        [
            new AuthenticationToken { Name = AccessToken, Value = tokens.AccessToken },
            new AuthenticationToken { Name = RefreshToken, Value = tokens.RefreshToken },
            new AuthenticationToken { Name = ExpiresAt, Value = DateTime.SpecifyKind(tokens.AccessTokenExpiresAt, DateTimeKind.Utc).ToString("o") },
        ]);
        return props;
    }

    public static Task SignInAsync(HttpContext http, TokenResponse tokens, bool persistent) =>
        http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            CreatePrincipal(tokens.AccessToken),
            CreateProperties(tokens, persistent));
}
