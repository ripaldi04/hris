using System.Text.Json;
using HRIS.Attendance.Api.Contracts;
using HRIS.Attendance.Api.Domain;
using HRIS.Attendance.Api.Services;
using HRIS.BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Attendance.Tests;

public class EventAndSummaryTests
{
    private static readonly Guid BudiEmployee = Guid.NewGuid();

    private static TestContext WithEmail(string? email)
    {
        var ctx = new TestContext();
        ctx.Directory.Current = new EmployeeInfo(BudiEmployee, "EMP-00001", "Budi", 2, "Information Technology", "Active", email);
        return ctx;
    }

    [Fact]
    public async Task Peninjauan_cuti_menulis_event_ke_outbox()
    {
        using var ctx = WithEmail("budi@hris.local");
        var leave = (await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-08", "2026-06-09"))).Value!;
        Assert.Empty(ctx.Db.Outbox);

        await ctx.Leaves.ReviewAsync(TestContext.Hr, "HR Tes", leave.Id, approve: false, note: "Tenggat proyek");

        var message = await ctx.Db.Outbox.SingleAsync(m => m.Type == EventNames.LeaveReviewed);
        var e = JsonSerializer.Deserialize<LeaveReviewed>(message.Payload, OutboxExtensions.Json)!;
        Assert.Equal("budi@hris.local", e.Email);
        Assert.False(e.Approved);
        Assert.Equal("Tenggat proyek", e.Note);
        Assert.Equal(2, e.WorkingDays);
    }

    [Fact]
    public async Task Tanpa_email_tidak_ada_event()
    {
        using var ctx = WithEmail(null);
        var leave = (await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-08", "2026-06-09"))).Value!;

        await ctx.Leaves.ReviewAsync(TestContext.Hr, "HR Tes", leave.Id, approve: true, note: null);

        // Email tidak dikirim, tetapi persetujuannya tetap tercatat di audit.
        Assert.Empty(ctx.Db.Outbox.Where(m => m.Type == EventNames.LeaveReviewed));
        var audit = await ctx.Db.Outbox.SingleAsync(m => m.Type == EventNames.AuditRecorded);
        Assert.Contains("Menyetujui cuti tahunan Budi", audit.Payload);
    }

    [Fact]
    public async Task Peninjauan_yang_ditolak_aturan_tidak_menulis_event()
    {
        using var ctx = WithEmail("budi@hris.local");
        var leave = (await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-08", "2026-06-09"))).Value!;

        var self = await ctx.Leaves.ReviewAsync(TestContext.Budi, "Budi", leave.Id, approve: true, note: null);

        Assert.Equal(ResultKind.Conflict, self.Kind);
        Assert.Empty(ctx.Db.Outbox);
    }

    [Fact]
    public async Task Rekap_bulanan_menghitung_hadir_terlambat_dan_cuti_tanpa_gaji_di_bulan_itu()
    {
        using var ctx = WithEmail("budi@hris.local");
        ctx.Clock.SetJakarta(2026, 6, 1, 8, 30);
        await ctx.Attendance.CheckInAsync(TestContext.Budi); // terlambat 30 menit
        ctx.Clock.SetJakarta(2026, 6, 2, 8, 0);
        await ctx.Attendance.CheckInAsync(TestContext.Budi);

        // Senin 29 Juni s.d. Jumat 3 Juli: yang jatuh di Juni hanya 29 dan 30.
        var unpaid = (await ctx.Leaves.CreateAsync(TestContext.Budi,
            new LeaveCreateRequest(LeaveType.Unpaid, new DateOnly(2026, 6, 29), new DateOnly(2026, 7, 3), "Urusan keluarga"))).Value!;
        await ctx.Leaves.ReviewAsync(TestContext.Hr, "HR Tes", unpaid.Id, approve: true, note: null);
        // Cuti sakit tidak dihitung sebagai cuti tanpa gaji.
        var sick = (await ctx.Leaves.CreateAsync(TestContext.Budi,
            new LeaveCreateRequest(LeaveType.Sick, new DateOnly(2026, 6, 10), new DateOnly(2026, 6, 10), "Demam"))).Value!;
        await ctx.Leaves.ReviewAsync(TestContext.Hr, "HR Tes", sick.Id, approve: true, note: null);

        var june = Assert.Single(await ctx.Attendance.MonthSummaryAsync(2026, 6));
        var july = Assert.Single(await ctx.Attendance.MonthSummaryAsync(2026, 7));

        Assert.Equal(new AttendanceSummaryResponse(BudiEmployee, 2, 30, 2), june);
        Assert.Equal(new AttendanceSummaryResponse(BudiEmployee, 0, 0, 3), july);
    }
}
