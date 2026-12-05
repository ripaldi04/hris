using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Web.Controllers;

/// <summary>Penggajian per periode (Admin/HR).</summary>
[Authorize(Roles = AppRoles.AdminOrHR)]
public class PayrollController(PayrollApiClient api) : Controller
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Jakarta");

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone);
        return View(new PayrollIndexViewModel { Runs = await api.RunsAsync(ct), Year = today.Year, Month = today.Month });
    }

    /// <summary>Hitung gaji satu periode. Bila sudah ada draft, draft itu dihitung ulang.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int year, int month, CancellationToken ct)
    {
        var r = await api.CreateRunAsync(year, month, ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Index));
        }

        var run = r.Value!;
        TempData["Success"] = $"Gaji {Display.Period(year, month)} dihitung untuk {run.Run.EmployeeCount} karyawan.";
        if (run.Skipped.Count > 0)
            TempData["Error"] = $"Belum punya data gaji, jadi tidak ikut dihitung: {string.Join(", ", run.Skipped)}.";
        return RedirectToAction(nameof(Run), new { id = run.Run.Id });
    }

    public async Task<IActionResult> Run(Guid id, CancellationToken ct)
    {
        var r = await api.RunAsync(id, ct);
        return r.Ok ? View(r.Value) : NotFound();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Finalize(Guid id, CancellationToken ct)
    {
        var r = await api.FinalizeRunAsync(id, ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok
            ? "Penggajian final. Slip gaji sudah bisa dilihat karyawan dan email pemberitahuan sedang dikirim."
            : r.Error;
        return RedirectToAction(nameof(Run), new { id });
    }
}

/// <summary>Slip gaji milik sendiri. Admin/HR juga bisa membuka slip karyawan lain dari halaman penggajian.</summary>
[Authorize]
public class PayslipsController(PayrollApiClient api) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct) => View(await api.MyPayslipsAsync(ct));

    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        var r = await api.PayslipAsync(id, ct);
        return r.Ok ? View(r.Value) : NotFound();
    }
}
