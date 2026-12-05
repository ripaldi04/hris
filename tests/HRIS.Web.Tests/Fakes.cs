using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using HRIS.Web.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace HRIS.Web.Tests;

public class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Pengganti layanan autentikasi ASP.NET Core: menyimpan "cookie" login di memori.</summary>
public class FakeAuthService : IAuthenticationService
{
    public AuthenticationTicket? Ticket { get; set; }
    public int SignInCount { get; private set; }

    public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
        Task.FromResult(Ticket is null ? AuthenticateResult.NoResult() : AuthenticateResult.Success(Ticket));

    public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
    {
        Ticket = new AuthenticationTicket(principal, properties, scheme ?? "Cookies");
        SignInCount++;
        return Task.CompletedTask;
    }

    public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
    {
        Ticket = null;
        return Task.CompletedTask;
    }

    public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
}

/// <summary>HttpMessageHandler palsu: mencatat request dan menjawab sesuai fungsi yang diberikan.</summary>
public class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(request);
        return Task.FromResult(respond(request));
    }

    public static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
}

public static class Tokens
{
    public static string Jwt(string sub = "11111111-1111-1111-1111-111111111111", string name = "Budi", params string[] roles)
    {
        var claims = new List<Claim> { new("sub", sub), new("name", name), new("email", "budi@hris.test"), new("jti", Guid.NewGuid().ToString()) };
        claims.AddRange(roles.Select(r => new Claim("role", r)));
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(new string('k', 48)));
        var token = new JwtSecurityToken("hris-identity", "hris", claims, expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static TokenResponse Pair(DateTime accessExpires, string refresh = "refresh-1") =>
        new(Jwt(roles: "HR"), accessExpires, refresh, accessExpires.AddDays(7));
}

public static class Http
{
    public static (HttpContext Context, FakeAuthService Auth) Context()
    {
        var auth = new FakeAuthService();
        var services = new ServiceCollection().AddSingleton<IAuthenticationService>(auth).BuildServiceProvider();
        return (new DefaultHttpContext { RequestServices = services }, auth);
    }
}
