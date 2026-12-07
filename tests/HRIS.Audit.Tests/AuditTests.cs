using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using HRIS.Audit.Api.Data;
using HRIS.Audit.Api.Services;
using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;

namespace HRIS.Audit.Tests;

public class AuditRecorderTests
{
    private static readonly Guid Agus = Guid.NewGuid();

    private static AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase("audit-" + Guid.NewGuid()).Options);

    private static AuditRecorder Recorder(AppDbContext db) => new(db, TimeProvider.System, NullLogger<AuditRecorder>.Instance);

    internal static string Event(string action, string summary, Guid? employeeId = null, DateTime? at = null, string actor = "HR Tes") =>
        JsonSerializer.Serialize(new AuditRecorded("payroll", action, Guid.NewGuid(), actor, "Salary", (employeeId ?? Guid.NewGuid()).ToString(),
            "Agus Setiawan", employeeId, summary,
            [new AuditChange("Gaji pokok", "Rp 5.000.000", "Rp 5.500.000")],
            at ?? new DateTime(2026, 12, 7, 3, 0, 0, DateTimeKind.Utc)), OutboxExtensions.Json);

    [Fact]
    public async Task Pesan_yang_sama_hanya_dicatat_sekali()
    {
        using var db = NewDb();
        var json = Event(AuditActions.SalaryUpdated, "Mengubah gaji Agus Setiawan", Agus);

        Assert.Equal(RecordOutcome.Saved, await Recorder(db).RecordAsync("msg-1", json));
        Assert.Equal(RecordOutcome.Duplicate, await Recorder(db).RecordAsync("msg-1", json));

        var log = Assert.Single(db.Logs);
        Assert.Equal(Agus, log.EmployeeId);
        Assert.Contains("Rp 5.500.000", log.ChangesJson);
    }

    [Theory]
    [InlineData("bukan json")]
    [InlineData("{\"service\":\"payroll\"}")]
    public async Task Isi_tidak_valid_tidak_disimpan(string json)
    {
        using var db = NewDb();
        Assert.Equal(RecordOutcome.Invalid, await Recorder(db).RecordAsync("msg-x", json));
        Assert.Empty(db.Logs);
    }

    [Fact]
    public async Task Catatan_tidak_bisa_diubah_atau_dihapus()
    {
        using var db = NewDb();
        await Recorder(db).RecordAsync("msg-2", Event(AuditActions.SalaryUpdated, "Mengubah gaji"));
        var log = await db.Logs.SingleAsync();

        log.Summary = "Diubah diam-diam";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());

        db.ChangeTracker.Clear();
        db.Logs.Remove(await db.Logs.SingleAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Filter_aksi_karyawan_dan_pencarian()
    {
        using var db = NewDb();
        var r = Recorder(db);
        await r.RecordAsync("a", Event(AuditActions.SalaryUpdated, "Mengubah gaji Agus Setiawan", Agus, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));
        await r.RecordAsync("b", Event(AuditActions.UserRolesChanged, "Mengubah peran akun budi", at: new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc)));
        await r.RecordAsync("c", Event(AuditActions.UserDeactivated, "Menonaktifkan akun sari", at: new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc), actor: "Administrator"));

        var reader = new AuditReader(db);

        var users = await reader.SearchAsync(new AuditQuery(Action: "user."));
        Assert.Equal(2, users.TotalCount);
        Assert.Equal("Menonaktifkan akun sari", users.Items[0].Summary); // terbaru dulu

        var agus = await reader.SearchAsync(new AuditQuery(EmployeeId: Agus));
        var only = Assert.Single(agus.Items);
        Assert.Equal(("Gaji pokok", "Rp 5.000.000", "Rp 5.500.000"), (only.Changes[0].Field, only.Changes[0].Before, only.Changes[0].After));

        Assert.Single((await reader.SearchAsync(new AuditQuery(Search: "Administrator"))).Items);
        Assert.Equal(2, (await reader.SearchAsync(new AuditQuery(From: new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc)))).TotalCount);
    }
}

/// <summary>Hak akses endpoint lewat HTTP: Admin melihat semua, HR hanya riwayat per karyawan.</summary>
public class AuditApiTests : IClassFixture<AuditApiTests.Factory>
{
    private const string Key = "kunci-integration-test-minimal-32-karakter!";
    private readonly Factory _factory;

    public AuditApiTests(Factory factory) => _factory = factory;

    public class Factory : WebApplicationFactory<Program>
    {
        private readonly string _dbName = "audit-api-" + Guid.NewGuid();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Jwt:Key", Key);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(_dbName));
                // Tidak ada RabbitMQ di tes.
                services.RemoveAll<IHostedService>();
            });
        }
    }

    private HttpClient As(string role)
    {
        var token = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: "hris-identity", audience: "hris",
            claims: [new Claim("sub", Guid.NewGuid().ToString()), new Claim("name", role), new Claim("role", role)],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key)), SecurityAlgorithms.HmacSha256)));
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task Hak_akses_sesuai_peran()
    {
        var employeeId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var recorder = scope.ServiceProvider.GetRequiredService<AuditRecorder>();
            await recorder.RecordAsync("api-1", AuditRecorderTests.Event(AuditActions.SalaryUpdated, "Mengubah gaji", employeeId));
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("HR").GetAsync("/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("Employee").GetAsync($"/audit/employee/{employeeId}")).StatusCode);

        var all = await As("Admin").GetFromJsonAsync<JsonElement>("/audit?action=salary.updated");
        Assert.Equal(1, all.GetProperty("totalCount").GetInt32());

        var history = await As("HR").GetFromJsonAsync<JsonElement>($"/audit/employee/{employeeId}");
        Assert.Equal("Mengubah gaji", history.GetProperty("items")[0].GetProperty("summary").GetString());
    }
}
