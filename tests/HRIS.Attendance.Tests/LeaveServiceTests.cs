using HRIS.Attendance.Api.Contracts;
using HRIS.Attendance.Api.Domain;
using HRIS.Attendance.Api.Services;

namespace HRIS.Attendance.Tests;

public class LeaveServiceTests
{
    [Fact]
    public async Task Pengajuan_menghitung_hari_kerja_dan_mengurangi_saldo()
    {
        using var ctx = new TestContext();

        // Jumat 5 s.d. Selasa 9 Juni = 3 hari kerja.
        var r = await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-05", "2026-06-09"));
        var balance = await ctx.Leaves.BalanceAsync(TestContext.Budi, 2026);

        Assert.Equal(ResultKind.Ok, r.Kind);
        Assert.Equal(3, r.Value!.WorkingDays);
        Assert.Equal("Pending", r.Value.Status);
        Assert.Equal(new LeaveBalanceResponse(2026, 12, 0, 3, 9), balance);
    }

    [Theory]
    [InlineData("2026-06-10", "2026-06-09")] // selesai sebelum mulai
    [InlineData("2026-05-29", "2026-06-02")] // mulai di masa lalu
    [InlineData("2026-06-06", "2026-06-07")] // hanya akhir pekan
    [InlineData("2026-12-30", "2027-01-04")] // lewat pergantian tahun
    public async Task Tanggal_tidak_valid_ditolak(string start, string end)
    {
        using var ctx = new TestContext();

        var r = await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual(start, end));

        Assert.Equal(ResultKind.Invalid, r.Kind);
    }

    [Fact]
    public async Task Pengajuan_yang_bertumpuk_ditolak()
    {
        using var ctx = new TestContext();
        await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-08", "2026-06-10"));

        var r = await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-10", "2026-06-12"));

        Assert.Equal(ResultKind.Conflict, r.Kind);
    }

    [Fact]
    public async Task Cuti_tahunan_melebihi_saldo_ditolak_tetapi_cuti_sakit_tidak_memakai_saldo()
    {
        using var ctx = new TestContext();
        await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-08", "2026-06-19")); // 10 hari

        var tooMuch = await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-07-06", "2026-07-08")); // 3 hari, sisa 2
        var sick = await ctx.Leaves.CreateAsync(TestContext.Budi,
            new LeaveCreateRequest(LeaveType.Sick, new DateOnly(2026, 7, 6), new DateOnly(2026, 7, 8), "Demam"));

        Assert.Equal(ResultKind.Invalid, tooMuch.Kind);
        Assert.Equal(ResultKind.Ok, sick.Kind);
    }

    [Fact]
    public async Task HR_menyetujui_dan_saldo_berpindah_dari_pending_ke_terpakai()
    {
        using var ctx = new TestContext();
        var leave = (await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-08", "2026-06-09"))).Value!;

        var r = await ctx.Leaves.ReviewAsync(TestContext.Hr, "Sari HR", leave.Id, approve: true, "Selamat berlibur");
        var balance = await ctx.Leaves.BalanceAsync(TestContext.Budi, 2026);

        Assert.Equal("Approved", r.Value!.Status);
        Assert.Equal("Sari HR", r.Value.ReviewedByName);
        Assert.Equal(new LeaveBalanceResponse(2026, 12, 2, 0, 10), balance);
    }

    [Fact]
    public async Task Tidak_bisa_meninjau_pengajuan_sendiri_atau_yang_sudah_ditinjau()
    {
        using var ctx = new TestContext();
        var leave = (await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-08", "2026-06-09"))).Value!;

        var self = await ctx.Leaves.ReviewAsync(TestContext.Budi, "Budi", leave.Id, approve: true, null);
        await ctx.Leaves.ReviewAsync(TestContext.Hr, "Sari HR", leave.Id, approve: false, "Sedang sibuk");
        var twice = await ctx.Leaves.ReviewAsync(TestContext.Hr, "Sari HR", leave.Id, approve: true, null);

        Assert.Equal(ResultKind.Conflict, self.Kind);
        Assert.Equal(ResultKind.Conflict, twice.Kind);
    }

    [Fact]
    public async Task Karyawan_hanya_bisa_membatalkan_pengajuan_sendiri_yang_masih_menunggu()
    {
        using var ctx = new TestContext();
        var leave = (await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-08", "2026-06-09"))).Value!;

        var other = await ctx.Leaves.CancelAsync(TestContext.Hr, leave.Id);
        var mine = await ctx.Leaves.CancelAsync(TestContext.Budi, leave.Id);
        var again = await ctx.Leaves.CancelAsync(TestContext.Budi, leave.Id);

        Assert.Equal(ResultKind.NotFound, other.Kind);
        Assert.Equal("Cancelled", mine.Value!.Status);
        Assert.Equal(ResultKind.Conflict, again.Kind);
        Assert.Equal(12, (await ctx.Leaves.BalanceAsync(TestContext.Budi, 2026)).Remaining);
    }

    [Fact]
    public async Task Daftar_untuk_HR_menaruh_yang_menunggu_di_atas()
    {
        using var ctx = new TestContext();
        var a = (await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-08", "2026-06-08"))).Value!;
        await ctx.Leaves.ReviewAsync(TestContext.Hr, "Sari HR", a.Id, approve: true, null);
        ctx.Clock.SetJakarta(2026, 6, 1, 9, 0);
        await ctx.Leaves.CreateAsync(TestContext.Budi, TestContext.Annual("2026-06-15", "2026-06-15"));

        var all = await ctx.Leaves.ListAsync(null, 1, 20);
        var pending = await ctx.Leaves.ListAsync(LeaveStatus.Pending, 1, 20);

        Assert.Equal("Pending", all.Items[0].Status);
        Assert.Single(pending.Items);
    }
}
