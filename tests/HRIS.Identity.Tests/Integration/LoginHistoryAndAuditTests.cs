using System.Net;
using System.Net.Http.Json;
using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks.Messaging;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Services;

namespace HRIS.Identity.Tests.Integration;

/// <summary>Riwayat login dan catatan audit (event ke outbox) dari Identity service.</summary>
public class LoginHistoryAndAuditTests(IdentityApiFactory factory) : IClassFixture<IdentityApiFactory>
{
    private const string Password = "Rahasia_Tes_123";

    private async Task<HttpClient> AdminAsync() =>
        await factory.CreateClientAsAsync(IdentityApiFactory.AdminEmail, IdentityApiFactory.AdminPassword);

    private Task<AuditRecorded> AuditFor(Guid userId, string action) =>
        factory.LastEventAsync<AuditRecorded>(EventNames.AuditRecorded, e => e.EntityId == userId.ToString() && e.Action == action);

    private Task<int> AuditCount(Guid userId, string action) =>
        factory.CountEventsAsync(EventNames.AuditRecorded, p => p.Contains(userId.ToString()) && p.Contains($"\"{action}\""));

    [Fact]
    public async Task Login_berhasil_dan_gagal_tercatat_di_riwayat_sendiri_dengan_ip_dari_web()
    {
        var (_, email) = await factory.CreateUserAsync();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(LoginClient.IpHeader, "203.0.113.7");
        client.DefaultRequestHeaders.Add(LoginClient.UserAgentHeader, "Browser Tes/1.0");

        var wrong = await client.PostAsJsonAsync("/auth/login", new { email, password = "salah-sekali-123" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var me = await factory.CreateClientAsAsync(email, Password);
        var logins = await me.GetFromJsonAsync<List<LoginAttemptResponse>>("/auth/logins");

        Assert.Equal(2, logins!.Count);
        Assert.True(logins[0].Succeeded);
        var failed = logins[1];
        Assert.False(failed.Succeeded);
        Assert.Equal("wrong-password", failed.FailureReason);
        Assert.Equal("203.0.113.7", failed.IpAddress);
        Assert.Equal("Browser Tes/1.0", failed.UserAgent);
    }

    [Fact]
    public async Task Admin_melihat_percobaan_dengan_email_tidak_terdaftar_dan_karyawan_tidak_boleh()
    {
        var unknown = $"tidak.ada.{Guid.NewGuid():N}@integration.test";
        await factory.CreateClient().PostAsJsonAsync("/auth/login", new { email = unknown, password = "apa-saja-123" });

        var admin = await AdminAsync();
        var page = await admin.GetFromJsonAsync<PagedResult<LoginAttemptResponse>>($"/users/logins?search={unknown}&succeeded=false");
        var row = Assert.Single(page!.Items);
        Assert.Null(row.UserId);
        Assert.Equal("unknown-account", row.FailureReason);

        var (_, email) = await factory.CreateUserAsync();
        var employee = await factory.CreateClientAsAsync(email, Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/users/logins")).StatusCode);
    }

    [Fact]
    public async Task Akun_nonaktif_tercatat_dengan_alasannya()
    {
        var (id, email) = await factory.CreateUserAsync();
        var admin = await AdminAsync();
        (await admin.PutAsJsonAsync($"/users/{id}/active", new { isActive = false })).EnsureSuccessStatusCode();

        await factory.CreateClient().PostAsJsonAsync("/auth/login", new { email, password = Password });

        var page = await admin.GetFromJsonAsync<PagedResult<LoginAttemptResponse>>($"/users/logins?userId={id}");
        Assert.Equal("inactive", page!.Items[0].FailureReason);
    }

    [Fact]
    public async Task Perubahan_peran_dan_status_akun_dicatat_dengan_pelaku_dan_perubahannya()
    {
        var (id, _) = await factory.CreateUserAsync();
        var admin = await AdminAsync();

        (await admin.PutAsJsonAsync($"/users/{id}/roles", new { roles = new[] { "Employee", "HR" } })).EnsureSuccessStatusCode();
        var roles = await AuditFor(id, AuditActions.UserRolesChanged);
        Assert.Equal("identity", roles.Service);
        Assert.Equal("Administrator", roles.ActorName);
        Assert.NotNull(roles.ActorId);
        var change = Assert.Single(roles.Changes);
        Assert.Equal(("Peran", "Employee", "Employee, HR"), (change.Field, change.Before, change.After));

        (await admin.PutAsJsonAsync($"/users/{id}/active", new { isActive = false })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/users/{id}/active", new { isActive = false })).EnsureSuccessStatusCode();
        // Menonaktifkan akun yang sudah nonaktif tidak membuat catatan baru.
        Assert.Equal(1, await AuditCount(id, AuditActions.UserDeactivated));
    }

    [Fact]
    public async Task Undangan_dicatat_atas_nama_hr_dan_aktivasi_atas_nama_karyawan_sendiri()
    {
        var email = $"audit.{Guid.NewGuid():N}@integration.test";
        var r = await (await AdminAsync()).PostAsJsonAsync("/users/invitations", new { email, fullName = "Sinta Audit" });
        var invite = (await r.Content.ReadFromJsonAsync<InviteResponse>())!;

        var invited = await AuditFor(invite.User.Id, AuditActions.UserInvited);
        Assert.Equal("Administrator", invited.ActorName);
        Assert.Contains("Sinta Audit", invited.Summary);

        var token = (await factory.LastEventAsync<UserInvited>(EventNames.UserInvited, e => e.Email == email)).Token;
        (await factory.CreateClient().PostAsJsonAsync("/auth/password/set", new { token, newPassword = "Password_Baru_123" }))
            .EnsureSuccessStatusCode();

        var activated = await AuditFor(invite.User.Id, AuditActions.PasswordSet);
        Assert.Equal(invite.User.Id, activated.ActorId);
        Assert.Equal("Sinta Audit", activated.ActorName);
        // Token rahasia tidak boleh ikut tersimpan di catatan audit.
        Assert.Equal(0, await factory.CountEventsAsync(EventNames.AuditRecorded, p => p.Contains(token)));
    }
}
