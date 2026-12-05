using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HRIS.Web.Controllers;

[Authorize]
public class AttendanceController(AttendanceApiClient api, EmployeeApiClient employees) : Controller
{
    /// <summary>Absen hari ini dan riwayat bulanan milik sendiri.</summary>
    public async Task<IActionResult> Index(int? year, int? month, CancellationToken ct)
    {
        var today = await api.TodayAsync(ct);
        var y = year ?? today.WorkDate.Year;
        var m = month is >= 1 and <= 12 ? month.Value : today.WorkDate.Month;

        return View(new MyAttendanceViewModel
        {
            Today = today,
            Year = y,
            Month = m,
            History = await api.MonthAsync(y, m, ct),
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckIn(CancellationToken ct)
    {
        var r = await api.CheckInAsync(ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok
            ? $"Absen masuk tercatat pukul {Display.Time(r.Value!.CheckInAt)}" + (r.Value.IsLate ? $" (terlambat {r.Value.LateMinutes} menit)." : ".")
            : r.Error;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckOut(CancellationToken ct)
    {
        var r = await api.CheckOutAsync(ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok
            ? $"Absen pulang tercatat pukul {Display.Time(r.Value!.CheckOutAt)}. Total {r.Value.WorkedHours:0.##} jam."
            : r.Error;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Rekap absensi semua karyawan per tanggal.</summary>
    [Authorize(Roles = AppRoles.AdminOrHR)]
    public async Task<IActionResult> Daily(DateOnly? date, int? departmentId, int page = 1, CancellationToken ct = default)
    {
        var day = date ?? (await api.TodayAsync(ct)).WorkDate;
        return View(new DailyAttendanceViewModel
        {
            Date = day,
            DepartmentId = departmentId,
            Result = await api.DailyAsync(day, departmentId, Math.Max(1, page), ct),
            Departments = (await employees.DepartmentsAsync(includeInactive: true, ct: ct))
                .Select(d => new SelectListItem(d.Name, d.Id.ToString(), d.Id == departmentId)).ToList(),
        });
    }
}
