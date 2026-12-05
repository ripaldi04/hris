using HRIS.Attendance.Api.Contracts;
using HRIS.Attendance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Attendance.Api.Controllers;

/// <summary>Absensi masuk dan pulang. Setiap karyawan mengabsen dirinya sendiri; Admin/HR melihat rekap.</summary>
[Route("attendance")]
[Authorize]
public class AttendanceController(AttendanceService attendance, WorkCalendar calendar) : ApiControllerBase
{
    [HttpGet("today")]
    public Task<TodayResponse> Today(CancellationToken ct) => attendance.TodayAsync(UserId, ct);

    [HttpPost("check-in")]
    public async Task<IActionResult> CheckIn(CancellationToken ct) =>
        FromResult(await attendance.CheckInAsync(UserId, ct));

    [HttpPost("check-out")]
    public async Task<IActionResult> CheckOut(CancellationToken ct) =>
        FromResult(await attendance.CheckOutAsync(UserId, ct));

    /// <summary>Riwayat absensi sendiri per bulan. Default: bulan ini.</summary>
    [HttpGet("me")]
    public async Task<IActionResult> Mine([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
    {
        var today = calendar.Today;
        var y = year ?? today.Year;
        var m = month ?? today.Month;
        if (m is < 1 or > 12 || y is < 2000 or > 2100)
            return Problem(statusCode: 400, title: "Bulan atau tahun tidak valid.");
        return Ok(await attendance.MonthAsync(UserId, y, m, ct));
    }

    /// <summary>Rekap sebulan per karyawan: hari hadir, menit terlambat, hari cuti di luar tanggungan.</summary>
    [Authorize(Roles = AdminOrHR)]
    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] int year, [FromQuery] int month, CancellationToken ct)
    {
        if (month is < 1 or > 12 || year is < 2000 or > 2100)
            return Problem(statusCode: 400, title: "Bulan atau tahun tidak valid.");
        return Ok(await attendance.MonthSummaryAsync(year, month, ct));
    }

    /// <summary>Rekap absensi semua karyawan pada satu tanggal. Default: hari ini.</summary>
    [Authorize(Roles = AdminOrHR)]
    [HttpGet]
    public Task<PagedResult<AttendanceResponse>> Daily(
        [FromQuery] DateOnly? date, [FromQuery] int? departmentId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        attendance.DailyAsync(date ?? calendar.Today, departmentId, page, pageSize, ct);
}
