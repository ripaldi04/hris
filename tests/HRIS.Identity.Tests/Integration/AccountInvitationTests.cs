using System.Net;
using System.Net.Http.Json;
using HRIS.BuildingBlocks.Messaging;
using HRIS.Identity.Api.Contracts;

namespace HRIS.Identity.Tests.Integration;

/// <summary>Undangan akun dan lupa password lewat HTTP. Token diambil dari event di outbox, seperti yang dibaca Notification service.</summary>
public class AccountInvitationTests(IdentityApiFactory factory) : IClassFixture<IdentityApiFactory>
{
    private const string NewPassword = "Password_Baru_123";

    private static string NewEmail() => $"undangan.{Guid.NewGuid():N}@integration.test";

    private async Task<HttpClient> AdminAsync() =>
        await factory.CreateClientAsAsync(IdentityApiFactory.AdminEmail, IdentityApiFactory.AdminPassword);

    private async Task<InviteResponse> InviteAsync(HttpClient client, string email, string name = "Budi Undangan")
    {
        var r = await client.PostAsJsonAsync("/users/invitations", new { email, fullName = name });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<InviteResponse>())!;
    }

    private Task<UserInvited> InvitationFor(string email) =>
        factory.LastEventAsync<UserInvited>(EventNames.UserInvited, e => e.Email == email);

    [Fact]
    public async Task Undangan_membuat_akun_tanpa_password_dan_mengirim_event_email()
    {
        var email = NewEmail();
        var invite = await InviteAsync(await AdminAsync(), email);

        Assert.Equal("Invited", invite.Outcome);
        Assert.Null(invite.User.ActivatedAt);
        Assert.Equal(["Employee"], invite.User.Roles);

        var e = await InvitationFor(email);
        Assert.Equal(invite.User.Id, e.UserId);
        Assert.False(string.IsNullOrWhiteSpace(e.Token));
        Assert.Equal("Administrator", e.InvitedByName);

        // Belum punya password, jadi belum bisa login dengan password apa pun.
        var login = await factory.CreateClient().PostAsJsonAsync("/auth/login", new { email, password = "apa-saja-123" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Karyawan_membuat_password_dari_tautan_lalu_bisa_login_dan_tautan_tidak_bisa_dipakai_lagi()
    {
        var email = NewEmail();
        await InviteAsync(await AdminAsync(), email);
        var token = (await InvitationFor(email)).Token;
        var client = factory.CreateClient();

        var check = await client.PostAsJsonAsync("/auth/password/check", new { token });
        var info = await check.Content.ReadFromJsonAsync<TokenInfoResponse>();
        Assert.Equal(email, info!.Email);
        Assert.Equal("Invitation", info.Purpose);

        var set = await client.PostAsJsonAsync("/auth/password/set", new { token, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);

        await factory.LoginAsync(email, NewPassword);

        var again = await client.PostAsJsonAsync("/auth/password/set", new { token, newPassword = "Password_Lain_456" });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task Kirim_ulang_membatalkan_tautan_lama()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        await InviteAsync(admin, email);
        var oldToken = (await InvitationFor(email)).Token;

        var resend = await InviteAsync(admin, email);
        Assert.Equal("Resent", resend.Outcome);
        var newToken = (await InvitationFor(email)).Token;
        Assert.NotEqual(oldToken, newToken);

        var client = factory.CreateClient();
        var old = await client.PostAsJsonAsync("/auth/password/set", new { token = oldToken, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.BadRequest, old.StatusCode);
        var fresh = await client.PostAsJsonAsync("/auth/password/set", new { token = newToken, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.NoContent, fresh.StatusCode);
    }

    [Fact]
    public async Task Mengundang_email_yang_sudah_aktif_tidak_mengirim_email()
    {
        var (id, email) = await factory.CreateUserAsync();

        var invite = await InviteAsync(await AdminAsync(), email);

        Assert.Equal("AlreadyActive", invite.Outcome);
        Assert.Equal(id, invite.User.Id);
        Assert.Equal(0, await factory.CountEventsAsync(EventNames.UserInvited, p => p.Contains(email)));
    }

    [Fact]
    public async Task Karyawan_tidak_boleh_mengundang()
    {
        var (_, email) = await factory.CreateUserAsync(password: "Rahasia_Tes_123");
        var employee = await factory.CreateClientAsAsync(email, "Rahasia_Tes_123");

        var r = await employee.PostAsJsonAsync("/users/invitations", new { email = NewEmail(), fullName = "Siapa" });

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Lupa_password_mengganti_password_dan_mencabut_sesi_lama()
    {
        const string oldPassword = "Rahasia_Tes_123";
        var (_, email) = await factory.CreateUserAsync(password: oldPassword);
        var client = factory.CreateClient();
        var loginOld = await client.PostAsJsonAsync("/auth/login", new { email, password = oldPassword });
        var oldTokens = (await loginOld.Content.ReadFromJsonAsync<TokenResponse>())!;

        var forgot = await client.PostAsJsonAsync("/auth/password/forgot", new { email });
        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
        var e = await factory.LastEventAsync<PasswordResetRequested>(EventNames.PasswordResetRequested, x => x.Email == email);

        var set = await client.PostAsJsonAsync("/auth/password/set", new { token = e.Token, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);

        var withOld = await client.PostAsJsonAsync("/auth/login", new { email, password = oldPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, withOld.StatusCode);
        await factory.LoginAsync(email, NewPassword);

        var refresh = await client.PostAsJsonAsync("/auth/refresh", new { refreshToken = oldTokens.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Lupa_password_email_tidak_terdaftar_tetap_202_tanpa_event()
    {
        var email = NewEmail();

        var r = await factory.CreateClient().PostAsJsonAsync("/auth/password/forgot", new { email });

        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        Assert.Equal(0, await factory.CountEventsAsync(EventNames.PasswordResetRequested, p => p.Contains(email)));
    }

    [Fact]
    public async Task Lupa_password_untuk_akun_yang_belum_diaktifkan_tidak_mengirim_email()
    {
        var email = NewEmail();
        await InviteAsync(await AdminAsync(), email);

        await factory.CreateClient().PostAsJsonAsync("/auth/password/forgot", new { email });

        Assert.Equal(0, await factory.CountEventsAsync(EventNames.PasswordResetRequested, p => p.Contains(email)));
    }

    [Fact]
    public async Task Token_asal_ditolak()
    {
        var client = factory.CreateClient();
        var check = await client.PostAsJsonAsync("/auth/password/check", new { token = "token-palsu" });
        var set = await client.PostAsJsonAsync("/auth/password/set", new { token = "token-palsu", newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.BadRequest, check.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, set.StatusCode);
    }

    [Fact]
    public async Task HR_boleh_menonaktifkan_akun_karyawan_tapi_tidak_akun_HR_lain()
    {
        const string pw = "Rahasia_Tes_123";
        var (_, hrEmail) = await factory.CreateUserAsync("HR", pw);
        var (employeeId, _) = await factory.CreateUserAsync("Employee", pw);
        var (otherHrId, _) = await factory.CreateUserAsync("HR", pw);
        var hr = await factory.CreateClientAsAsync(hrEmail, pw);

        var ok = await hr.PutAsJsonAsync($"/users/{employeeId}/active", new { isActive = false });
        var denied = await hr.PutAsJsonAsync($"/users/{otherHrId}/active", new { isActive = false });

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.False((await ok.Content.ReadFromJsonAsync<UserResponse>())!.IsActive);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }
}
