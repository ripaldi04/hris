using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Services;

namespace HRIS.Identity.Tests.Integration;

/// <summary>Tes lewat HTTP: request sungguhan melewati routing, validasi, autentikasi JWT, dan otorisasi role.</summary>
public class IdentityApiTests(IdentityApiFactory factory) : IClassFixture<IdentityApiFactory>
{
    private const string Password = "Rahasia_Tes_123";

    [Fact]
    public async Task Health_check_mengembalikan_200()
    {
        var r = await factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task Login_password_salah_mengembalikan_401_problem_details()
    {
        var r = await factory.CreateClient().PostAsJsonAsync("/auth/login",
            new { email = IdentityApiFactory.AdminEmail, password = "salah-sekali" });

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Request_tidak_valid_mengembalikan_400()
    {
        var r = await factory.CreateClient().PostAsJsonAsync("/auth/login", new { email = "bukan-email", password = "" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Endpoint_terlindungi_butuh_token()
    {
        var anonymous = await factory.CreateClient().GetAsync("/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var admin = await factory.CreateClientAsAsync(IdentityApiFactory.AdminEmail, IdentityApiFactory.AdminPassword);
        var me = await admin.GetFromJsonAsync<UserResponse>("/auth/me");
        Assert.Equal(IdentityApiFactory.AdminEmail, me!.Email);
    }

    [Fact]
    public async Task Karyawan_tidak_boleh_melihat_daftar_user()
    {
        var (_, email) = await factory.CreateUserAsync("Employee", Password);
        var employee = await factory.CreateClientAsAsync(email, Password);

        var r = await employee.GetAsync("/users");

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Refresh_token_lama_tidak_bisa_dipakai_ulang()
    {
        var (_, email) = await factory.CreateUserAsync("Employee", Password);
        var client = factory.CreateClient();
        var login = await (await client.PostAsJsonAsync("/auth/login", new { email, password = Password }))
            .Content.ReadFromJsonAsync<TokenResponse>();

        var first = await client.PostAsJsonAsync("/auth/refresh", new { refreshToken = login!.RefreshToken });
        var reuse = await client.PostAsJsonAsync("/auth/refresh", new { refreshToken = login.RefreshToken });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
    }

    [Fact]
    public async Task Alur_mfa_lengkap_lewat_http()
    {
        var (userId, email) = await factory.CreateUserAsync("Employee", Password);
        var user = await factory.CreateClientAsAsync(email, Password);

        // Aktifkan MFA.
        var setup = await (await user.PostAsync("/auth/mfa/setup", null)).Content.ReadFromJsonAsync<MfaSetupResponse>();
        var enable = await user.PostAsJsonAsync("/auth/mfa/enable", new { code = Code(setup!.Secret) });
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
        var recovery = (await enable.Content.ReadFromJsonAsync<MfaEnableResponse>())!.RecoveryCodes;

        // Login sekarang butuh langkah kedua (202, tanpa token akses).
        var anonymous = factory.CreateClient();
        var login = await anonymous.PostAsJsonAsync("/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);
        var challenge = (await login.Content.ReadFromJsonAsync<MfaChallengeResponse>())!;
        Assert.True(challenge.MfaRequired);

        // Token MFA tidak bisa dipakai memanggil API.
        using (var req = new HttpRequestMessage(HttpMethod.Get, "/auth/me"))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", challenge.MfaToken);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(req)).StatusCode);
        }

        var wrong = await anonymous.PostAsJsonAsync("/auth/mfa/verify", new { mfaToken = challenge.MfaToken, code = "000000" });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var verify = await anonymous.PostAsJsonAsync("/auth/mfa/verify", new { mfaToken = challenge.MfaToken, code = recovery[0] });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var tokens = (await verify.Content.ReadFromJsonAsync<TokenResponse>())!;

        using (var req = new HttpRequestMessage(HttpMethod.Get, "/auth/mfa"))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            var status = await (await anonymous.SendAsync(req)).Content.ReadFromJsonAsync<MfaStatusResponse>();
            Assert.True(status!.Enabled);
            Assert.Equal(MfaService.RecoveryCodeCount - 1, status.RecoveryCodesLeft);
        }

        // Admin mereset MFA: user bisa login lagi dengan password saja.
        var admin = await factory.CreateClientAsAsync(IdentityApiFactory.AdminEmail, IdentityApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/users/{userId}/mfa/reset", null)).StatusCode);
        var again = await anonymous.PostAsJsonAsync("/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task Hanya_admin_yang_bisa_reset_mfa()
    {
        var (userId, _) = await factory.CreateUserAsync("Employee", Password);
        var (_, hrEmail) = await factory.CreateUserAsync("HR", Password);
        var hr = await factory.CreateClientAsAsync(hrEmail, Password);

        var r = await hr.PostAsync($"/users/{userId}/mfa/reset", null);

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    private static string Code(string secret) => Totp.Compute(Totp.Base32Decode(secret), Totp.StepAt(DateTimeOffset.UtcNow));
}
