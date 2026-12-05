using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace HRIS.Web.Infrastructure;

/// <summary>
/// Menempelkan access token dari cookie login ke setiap panggilan API.
/// Bila access token hampir habis, token diperbarui dulu dan cookie ditulis ulang.
/// </summary>
public class BearerTokenHandler(IHttpContextAccessor accessor, TokenRefresher refresher, TimeProvider clock) : DelegatingHandler
{
    private const string RefreshedKey = "hris:refreshed-tokens";
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var http = accessor.HttpContext ?? throw new InvalidOperationException("Tidak ada HttpContext.");
        var token = await GetAccessTokenAsync(http, ct);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await base.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new SessionExpiredException();
        if (response.StatusCode == HttpStatusCode.Forbidden)
            throw new ApiForbiddenException();
        return response;
    }

    private async Task<string> GetAccessTokenAsync(HttpContext http, CancellationToken ct)
    {
        // Token yang sudah diperbarui di request ini (cookie baru belum terbaca sampai request berikutnya).
        if (http.Items[RefreshedKey] is TokenResponse refreshed)
            return refreshed.AccessToken;

        var auth = await http.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (!auth.Succeeded || auth.Properties is null)
            throw new SessionExpiredException();

        var access = auth.Properties.GetTokenValue(AuthSession.AccessToken);
        var refresh = auth.Properties.GetTokenValue(AuthSession.RefreshToken);
        var expiresAt = DateTime.TryParse(auth.Properties.GetTokenValue(AuthSession.ExpiresAt),
            CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var exp) ? exp : DateTime.MinValue;

        if (access is not null && expiresAt.ToUniversalTime() - clock.GetUtcNow().UtcDateTime > RefreshMargin)
            return access;

        if (refresh is null)
            throw new SessionExpiredException();

        var tokens = await refresher.RefreshAsync(refresh, ct) ?? throw new SessionExpiredException();
        await AuthSession.SignInAsync(http, tokens, auth.Properties.IsPersistent);
        http.Items[RefreshedKey] = tokens;
        return tokens.AccessToken;
    }
}
