using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Web.Controllers;

[Authorize]
public class LeavesController(AttendanceApiClient api) : Controller
{
    /// <summary>Saldo cuti, form pengajuan, dan riwayat pengajuan milik sendiri.</summary>
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(await BuildAsync(new LeaveFormViewModel(), ct));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "Form")] LeaveFormViewModel form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(nameof(Index), await BuildAsync(form, ct));

        var r = await api.CreateLeaveAsync(form.ToRequest(), ct);
        if (!r.Ok)
        {
            ModelState.AddModelError(string.Empty, r.Error ?? "Gagal mengajukan cuti.");
            return View(nameof(Index), await BuildAsync(form, ct));
        }

        TempData["Success"] = $"Pengajuan {LeaveLabels.Type(r.Value!.Type).ToLowerInvariant()} {r.Value.WorkingDays} hari kerja terkirim dan menunggu persetujuan.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        var r = await api.CancelLeaveAsync(id, ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? "Pengajuan cuti dibatalkan." : r.Error;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Daftar pengajuan cuti semua karyawan untuk disetujui atau ditolak.</summary>
    [Authorize(Roles = AppRoles.AdminOrHR)]
    public async Task<IActionResult> Approvals(string? status = "Pending", int page = 1, CancellationToken ct = default) =>
        View(new LeaveApprovalViewModel
        {
            Status = status,
            // "All" berarti tanpa filter status; tanpa parameter sama sekali tetap menampilkan yang menunggu.
            Result = await api.LeavesAsync(status == "All" ? null : status, Math.Max(1, page), ct),
        });

    [Authorize(Roles = AppRoles.AdminOrHR)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(Guid id, bool approve, string? note, CancellationToken ct)
    {
        var r = await api.ReviewLeaveAsync(id, approve, note, ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok
            ? $"Cuti {r.Value!.EmployeeName} {(approve ? "disetujui" : "ditolak")}."
            : r.Error;
        return RedirectToAction(nameof(Approvals));
    }

    private async Task<MyLeavesViewModel> BuildAsync(LeaveFormViewModel form, CancellationToken ct) => new()
    {
        Form = form,
        Balance = await api.BalanceAsync(ct),
        Leaves = await api.MyLeavesAsync(ct),
    };
}
