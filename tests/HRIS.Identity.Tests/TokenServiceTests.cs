using System.IdentityModel.Tokens.Jwt;
using HRIS.Identity.Api.Domain;
using HRIS.Identity.Api.Services;

namespace HRIS.Identity.Tests;

public class TokenServiceTests
{
    [Fact]
    public void AccessToken_berisi_id_email_dan_role()
    {
        using var ctx = new TestContext();
        var user = new User { Email = "budi@hris.test", FullName = "Budi" };

        var (token, expiresAt) = ctx.Tokens.CreateAccessToken(user, [Roles.HR, Roles.Employee]);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal(user.Id.ToString(), jwt.Subject);
        Assert.Contains(jwt.Claims, c => c.Type == JwtRegisteredClaimNames.Email && c.Value == "budi@hris.test");
        Assert.Equal(
            [Roles.HR, Roles.Employee],
            jwt.Claims.Where(c => c.Type == TokenService.RoleClaim).Select(c => c.Value));
        Assert.Equal("hris-identity", jwt.Issuer);
        Assert.Equal(ctx.Clock.Now.UtcDateTime.AddMinutes(15), expiresAt);
    }

    [Fact]
    public void RefreshToken_acak_dan_hash_tidak_sama_dengan_token()
    {
        using var ctx = new TestContext();

        var a = ctx.Tokens.CreateRefreshToken();
        var b = ctx.Tokens.CreateRefreshToken();

        Assert.NotEqual(a.Token, b.Token);
        Assert.NotEqual(a.Token, a.Hash);
        Assert.Equal(TokenService.Hash(a.Token), a.Hash);
        Assert.Equal(ctx.Clock.Now.UtcDateTime.AddDays(7), a.ExpiresAt);
    }
}
