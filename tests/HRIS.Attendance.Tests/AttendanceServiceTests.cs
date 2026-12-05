using HRIS.Attendance.Api.Domain;
using HRIS.Attendance.Api.Services;

namespace HRIS.Attendance.Tests;

public class WorkCalendarTests
{
    [Fact]
    public void Hari_kerja_dihitung_tanpa_sabtu_minggu()
    {
        // Jumat 5 Juni s.d. Selasa 9 Juni 2026: Jumat, Senin, Selasa.
        Assert.Equal(3, WorkCalendar.WorkingDaysBetween(new DateOnly(2026, 6, 5), new DateOnly(2026, 6, 9)));
        Assert.Equal(0, WorkCalendar.WorkingDaysBetween(new DateOnly(2026, 6, 6), new DateOnly(2026, 6, 7)));
    }

    [Fact]
    public void Tanggal_kerja_memakai_zona_waktu_kantor()
    {
        using var ctx = new TestContext();
        // 1 Juni 23:30 UTC = 2 Juni 06:30 WIB.
        ctx.Clock.Now = new DateTimeOffset(2026, 6, 1, 23, 30, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 6, 2), ctx.Calendar.Today);
    }

    [Theory]
    [InlineData(8, 0, 0)]
    [InlineData(8, 15, 0)]   // masih dalam toleransi 15 menit
    [InlineData(8, 16, 16)]  // terlambat dihitung dari jam 08:00
    [InlineData(9, 30, 90)]
    public void Keterlambatan_dihitung_setelah_toleransi(int hour, int minute, int expected)
    {
        using var ctx = new TestContext();
        ctx.Clock.SetJakarta(2026, 6, 1, hour, minute);

        Assert.Equal(expected, ctx.Calendar.LateMinutes(ctx.Clock.Now.UtcDateTime));
    }
}

public class AttendanceServiceTests
{
    [Fact]
    public async Task CheckIn_tepat_waktu_lalu_checkout_menghitung_jam_kerja()
    {
        using var ctx = new TestContext();

        var inResult = await ctx.Attendance.CheckInAsync(TestContext.Budi);
        ctx.Clock.SetJakarta(2026, 6, 1, 17, 20);
        var outResult = await ctx.Attendance.CheckOutAsync(TestContext.Budi);

        Assert.Equal(ResultKind.Ok, inResult.Kind);
        Assert.False(inResult.Value!.IsLate);
        Assert.Equal("EMP-00001", inResult.Value.EmployeeNumber);
        Assert.Equal(9.5, outResult.Value!.WorkedHours);
    }

    [Fact]
    public async Task CheckIn_terlambat_ditandai()
    {
        using var ctx = new TestContext();
        ctx.Clock.SetJakarta(2026, 6, 1, 8, 40);

        var r = await ctx.Attendance.CheckInAsync(TestContext.Budi);

        Assert.True(r.Value!.IsLate);
        Assert.Equal(40, r.Value.LateMinutes);
    }

    [Fact]
    public async Task CheckIn_dua_kali_ditolak_dan_checkout_tanpa_checkin_ditolak()
    {
        using var ctx = new TestContext();

        var noIn = await ctx.Attendance.CheckOutAsync(TestContext.Budi);
        await ctx.Attendance.CheckInAsync(TestContext.Budi);
        var again = await ctx.Attendance.CheckInAsync(TestContext.Budi);
        await ctx.Attendance.CheckOutAsync(TestContext.Budi);
        var outAgain = await ctx.Attendance.CheckOutAsync(TestContext.Budi);

        Assert.Equal(ResultKind.Invalid, noIn.Kind);
        Assert.Equal(ResultKind.Conflict, again.Kind);
        Assert.Equal(ResultKind.Conflict, outAgain.Kind);
    }

    [Fact]
    public async Task CheckIn_ditolak_di_akhir_pekan()
    {
        using var ctx = new TestContext();
        ctx.Clock.SetJakarta(2026, 6, 6, 8, 0); // Sabtu

        Assert.Equal(ResultKind.Invalid, (await ctx.Attendance.CheckInAsync(TestContext.Budi)).Kind);
    }

    [Fact]
    public async Task CheckIn_ditolak_bila_akun_belum_terhubung_atau_karyawan_tidak_aktif()
    {
        using var ctx = new TestContext();

        ctx.Directory.Current = null;
        var notLinked = await ctx.Attendance.CheckInAsync(TestContext.Budi);
        ctx.Directory.Current = new(Guid.NewGuid(), "EMP-00009", "Lama", 2, "IT", "Resigned");
        var resigned = await ctx.Attendance.CheckInAsync(TestContext.Budi);

        Assert.Equal(ResultKind.Conflict, notLinked.Kind);
        Assert.Equal(ResultKind.Conflict, resigned.Kind);
    }

    [Fact]
    public async Task CheckIn_ditolak_saat_sedang_cuti()
    {
        using var ctx = new TestContext();
        ctx.Db.Leaves.Add(new LeaveRequest
        {
            UserId = TestContext.Budi, Type = LeaveType.Sick, Status = LeaveStatus.Approved,
            StartDate = new DateOnly(2026, 6, 1), EndDate = new DateOnly(2026, 6, 2), WorkingDays = 2, Reason = "Sakit",
        });
        await ctx.Db.SaveChangesAsync();

        var r = await ctx.Attendance.CheckInAsync(TestContext.Budi);
        var today = await ctx.Attendance.TodayAsync(TestContext.Budi);

        Assert.Equal(ResultKind.Conflict, r.Kind);
        Assert.NotNull(today.OnLeave);
    }

    [Fact]
    public async Task Rekap_harian_hanya_berisi_tanggal_yang_diminta()
    {
        using var ctx = new TestContext();
        await ctx.Attendance.CheckInAsync(TestContext.Budi);
        ctx.Clock.SetJakarta(2026, 6, 2, 7, 55);
        await ctx.Attendance.CheckInAsync(TestContext.Budi);

        var day1 = await ctx.Attendance.DailyAsync(new DateOnly(2026, 6, 1), null, 1, 50);
        var month = await ctx.Attendance.MonthAsync(TestContext.Budi, 2026, 6);

        Assert.Equal(1, day1.TotalCount);
        Assert.Equal(2, month.Count);
    }
}
