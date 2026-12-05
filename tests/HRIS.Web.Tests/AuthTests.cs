using System.Net;
using HRIS.Web.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;

namespace HRIS.Web.Tests;

public class AuthSessionTests
{
    [Fact]
    public void Principal_dibangun_dari_isi_access_token()
    {
        var principal = AuthSession.CreatePrincipal(Tokens.Jwt(name: "Sari", roles: ["Admin", "HR"]));

        Assert.True(principal.Identity!.IsAuthenticated);
        Assert.Equal("Sari", principal.Identity.Name);
        Assert.True(principal.IsInRole("Admin"));
        Assert.True(principal.IsInRole("HR"));
        Assert.False(principal.IsInRole("Employee"));
        Assert.DoesNotContain(principal.Claims, c => c.Type is "jti" or "exp");
    }

    [Fact]
    public void Token_disimpan_di_properti_cookie()
    {
        var expires = new DateTime(2026, 6, 1, 8, 15, 0, DateTimeKind.Utc);
        var props = AuthSession.CreateProperties(Tokens.Pair(expires), persistent: true);

        Assert.True(props.IsPersistent);
        Assert.Equal("refresh-1", props.GetTokenValue(AuthSession.RefreshToken));
        Assert.Equal(expires.ToString("o"), props.GetTokenValue(AuthSession.ExpiresAt));
        Assert.Equal(expires.AddDays(7), props.ExpiresUtc!.Value.UtcDateTime);
    }
}

public class BearerTokenHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private sealed class Rig
    {
        public ManualClock Clock { get; } = new(Now);
        public HttpContext Http { get; }
        public FakeAuthService Auth { get; }
        public StubHandler IdentityStub { get; }
        public StubHandler ApiStub { get; }
        public HttpClient Api { get; }
        public int RefreshCalls => IdentityStub.Requests.Count;

        public Rig(TokenResponse current, TokenResponse? refreshed, HttpStatusCode apiStatus = HttpStatusCode.OK)
        {
            (Http, Auth) = Tests.Http.Context();
            Auth.Ticket = new Microsoft.AspNetCore.Authentication.AuthenticationTicket(
                AuthSession.CreatePrincipal(current.AccessToken), AuthSession.CreateProperties(current, false), "Cookies");

            IdentityStub = new StubHandler(_ => refreshed is null
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : StubHandler.Json(refreshed));
            var identity = new IdentityClient(new HttpClient(IdentityStub) { BaseAddress = new Uri("http://identity/") });
            var refresher = new TokenRefresher(identity, new MemoryCache(new MemoryCacheOptions()));

            ApiStub = new StubHandler(_ => new HttpResponseMessage(apiStatus));
            var handler = new BearerTokenHandler(new HttpContextAccessor { HttpContext = Http }, refresher, Clock) { InnerHandler = ApiStub };
            Api = new HttpClient(handler) { BaseAddress = new Uri("http://api/") };
        }
    }

    [Fact]
    public async Task Token_yang_masih_berlaku_langsung_dipakai()
    {
        var current = Tokens.Pair(Now.UtcDateTime.AddMinutes(10));
        var rig = new Rig(current, refreshed: null);

        await rig.Api.GetAsync("x");

        Assert.Equal(current.AccessToken, rig.ApiStub.Requests[0].Headers.Authorization!.Parameter);
        Assert.Equal(0, rig.RefreshCalls);
    }

    [Fact]
    public async Task Token_hampir_habis_diperbarui_sekali_untuk_beberapa_panggilan()
    {
        var current = Tokens.Pair(Now.UtcDateTime.AddSeconds(30));
        var fresh = Tokens.Pair(Now.UtcDateTime.AddMinutes(15), "refresh-2");
        var rig = new Rig(current, fresh);

        await rig.Api.GetAsync("a");
        await rig.Api.GetAsync("b");

        Assert.Equal(1, rig.RefreshCalls);
        Assert.All(rig.ApiStub.Requests, r => Assert.Equal(fresh.AccessToken, r.Headers.Authorization!.Parameter));
        Assert.Equal("refresh-2", rig.Auth.Ticket!.Properties.GetTokenValue(AuthSession.RefreshToken));
        Assert.Equal(1, rig.Auth.SignInCount);
    }

    [Fact]
    public async Task Refresh_ditolak_berarti_sesi_habis()
    {
        var rig = new Rig(Tokens.Pair(Now.UtcDateTime.AddSeconds(-5)), refreshed: null);

        await Assert.ThrowsAsync<SessionExpiredException>(() => rig.Api.GetAsync("x"));
    }

    [Fact]
    public async Task Tanpa_cookie_login_berarti_sesi_habis()
    {
        var rig = new Rig(Tokens.Pair(Now.UtcDateTime.AddMinutes(10)), refreshed: null);
        rig.Auth.Ticket = null;

        await Assert.ThrowsAsync<SessionExpiredException>(() => rig.Api.GetAsync("x"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, typeof(SessionExpiredException))]
    [InlineData(HttpStatusCode.Forbidden, typeof(ApiForbiddenException))]
    public async Task Status_401_dan_403_dari_API_diubah_menjadi_exception(HttpStatusCode status, Type expected)
    {
        var rig = new Rig(Tokens.Pair(Now.UtcDateTime.AddMinutes(10)), refreshed: null, apiStatus: status);

        var ex = await Record.ExceptionAsync(() => rig.Api.GetAsync("x"));

        Assert.IsType(expected, ex);
    }
}

public class TokenRefresherTests
{
    [Fact]
    public async Task Refresh_token_yang_sama_hanya_ditukar_sekali_walau_diminta_bersamaan()
    {
        var fresh = Tokens.Pair(DateTime.UtcNow.AddMinutes(15), "refresh-2");
        var stub = new StubHandler(_ => StubHandler.Json(fresh));
        var identity = new IdentityClient(new HttpClient(stub) { BaseAddress = new Uri("http://identity/") });
        var cache = new MemoryCache(new MemoryCacheOptions());

        // Dua request (misalnya dua tab) dengan refresh token lama yang sama.
        var results = await Task.WhenAll(
            new TokenRefresher(identity, cache).RefreshAsync("refresh-1"),
            new TokenRefresher(identity, cache).RefreshAsync("refresh-1"));

        Assert.Single(stub.Requests);
        Assert.All(results, r => Assert.Equal("refresh-2", r!.RefreshToken));
    }
}
