using System.Text.Json;
using HRIS.BuildingBlocks.Messaging;
using HRIS.Notification.Api.Data;
using HRIS.Notification.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace HRIS.Notification.Tests;

public class FakeSender : IEmailSender
{
    public List<EmailMessage> Sent { get; } = [];
    public bool Fail { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (Fail) throw new InvalidOperationException("SMTP mati");
        Sent.Add(message);
        return Task.CompletedTask;
    }
}

public sealed class NotificationHandlerTests : IDisposable
{
    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly FakeSender _sender = new();
    private readonly NotificationHandler _handler;

    public NotificationHandlerTests()
    {
        _handler = new NotificationHandler(_db, _sender, new EmailTemplates("http://localhost:8080/"),
            TimeProvider.System, NullLogger<NotificationHandler>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, OutboxExtensions.Json);

    private static readonly PayslipIssued Payslip =
        new(Guid.NewGuid(), Guid.NewGuid(), "Budi", "budi@hris.local", 2026, 6, 8_985_267m);

    [Fact]
    public async Task Slip_gaji_dikirim_dengan_periode_dan_nominal_format_indonesia()
    {
        var r = await _handler.HandleAsync("m1", EventNames.PayslipIssued, Json(Payslip));

        Assert.Equal(HandleOutcome.Sent, r.Outcome);
        var mail = Assert.Single(_sender.Sent);
        Assert.Equal("budi@hris.local", mail.To);
        Assert.Equal("Slip gaji Juni 2026", mail.Subject);
        Assert.Contains("Rp 8.985.267", mail.Html);
        Assert.Contains($"http://localhost:8080/Payslips/Details/{Payslip.PayslipId}", mail.Html);

        var log = await _db.Logs.SingleAsync();
        Assert.Equal(NotificationStatus.Sent, log.Status);
        Assert.NotNull(log.SentAt);
    }

    [Fact]
    public async Task Pesan_yang_sama_hanya_menghasilkan_satu_email()
    {
        await _handler.HandleAsync("m1", EventNames.PayslipIssued, Json(Payslip));
        var again = await _handler.HandleAsync("m1", EventNames.PayslipIssued, Json(Payslip));

        Assert.Equal(HandleOutcome.Duplicate, again.Outcome);
        Assert.Single(_sender.Sent);
    }

    [Fact]
    public async Task Email_cuti_ditolak_memuat_catatan_yang_di_encode()
    {
        var e = new LeaveReviewed(Guid.NewGuid(), Guid.NewGuid(), "Budi <b>", "budi@hris.local", "Unpaid",
            new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 11), 1, false, "HR Tes", "Ada <script>tenggat</script>");

        await _handler.HandleAsync("m2", EventNames.LeaveReviewed, Json(e));

        var mail = Assert.Single(_sender.Sent);
        Assert.Equal("Pengajuan cuti ditolak", mail.Subject);
        Assert.Contains("11 Desember 2026", mail.Html);
        Assert.Contains("cuti di luar tanggungan", mail.Html);
        Assert.DoesNotContain("<script>", mail.Html);
        Assert.DoesNotContain("Budi <b>", mail.Html);
    }

    [Fact]
    public async Task Gagal_kirim_dicatat_lalu_berhasil_saat_dicoba_lagi()
    {
        _sender.Fail = true;
        var first = await _handler.HandleAsync("m3", EventNames.PayslipIssued, Json(Payslip));
        Assert.Equal(new HandleResult(HandleOutcome.Failed, 1), first);
        Assert.Equal(NotificationStatus.Failed, (await _db.Logs.SingleAsync()).Status);

        _sender.Fail = false;
        var second = await _handler.HandleAsync("m3", EventNames.PayslipIssued, Json(Payslip));
        Assert.Equal(new HandleResult(HandleOutcome.Sent, 2), second);
        Assert.Single(_sender.Sent);
    }

    [Theory]
    [InlineData("event.tidak.dikenal", "{}")]
    [InlineData(EventNames.PayslipIssued, "bukan json")]
    [InlineData(EventNames.PayslipIssued, "{\"employeeName\":\"Budi\"}")]
    public async Task Event_tidak_dikenal_atau_rusak_diabaikan(string type, string json)
    {
        var r = await _handler.HandleAsync("m4", type, json);

        Assert.Equal(HandleOutcome.Ignored, r.Outcome);
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task Undangan_akun_berisi_tautan_buat_password_dan_nama_di_encode()
    {
        var e = new UserInvited(Guid.NewGuid(), "rina@hris.local", "Rina <b>Wulandari</b>", "AbC-123_xyz",
            new DateTime(2026, 12, 10, 3, 0, 0, DateTimeKind.Utc), "HR Web Tes");

        var r = await _handler.HandleAsync("inv-1", EventNames.UserInvited, Json(e));

        Assert.Equal(HandleOutcome.Sent, r.Outcome);
        var mail = Assert.Single(_sender.Sent);
        Assert.Equal("rina@hris.local", mail.To);
        Assert.Equal("Undangan akun HRIS", mail.Subject);
        Assert.Contains("http://localhost:8080/Account/SetPassword?token=AbC-123_xyz", mail.Html);
        Assert.Contains("10 Desember 2026 10.00", mail.Html); // 03.00 UTC = 10.00 WIB (format jam Indonesia)
        Assert.DoesNotContain("<b>Wulandari</b>", mail.Html);
    }

    [Fact]
    public async Task Reset_password_berisi_tautan_dan_tidak_menyimpan_token_di_log()
    {
        var e = new PasswordResetRequested(Guid.NewGuid(), "agus@hris.local", "Agus", "token-rahasia-123",
            new DateTime(2026, 12, 7, 4, 0, 0, DateTimeKind.Utc));

        await _handler.HandleAsync("rst-1", EventNames.PasswordResetRequested, Json(e));

        var mail = Assert.Single(_sender.Sent);
        Assert.Equal("Reset password HRIS", mail.Subject);
        Assert.Contains("/Account/SetPassword?token=token-rahasia-123", mail.Html);
        var log = await _db.Logs.SingleAsync();
        Assert.DoesNotContain("token-rahasia-123", $"{log.Subject} {log.Recipient} {log.Error}");
    }
}
