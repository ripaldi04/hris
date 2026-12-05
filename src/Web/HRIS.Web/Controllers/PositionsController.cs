using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HRIS.Web.Controllers;

[Authorize]
public class PositionsController(EmployeeApiClient api) : Controller
{
    public async Task<IActionResult> Index(int? departmentId, CancellationToken ct)
    {
        var canEdit = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.HR);
        ViewBag.Departments = (await api.DepartmentsAsync(includeInactive: canEdit, ct: ct))
            .Select(d => new SelectListItem(d.Name, d.Id.ToString(), d.Id == departmentId)).ToList();
        ViewBag.DepartmentId = departmentId;
        return View(await api.PositionsAsync(departmentId, includeInactive: canEdit, ct: ct));
    }

    [Authorize(Roles = AppRoles.AdminOrHR)]
    [HttpGet]
    public async Task<IActionResult> Create(int? departmentId, CancellationToken ct) =>
        View("Form", await FillAsync(new PositionFormViewModel { DepartmentId = departmentId }, ct));

    [Authorize(Roles = AppRoles.AdminOrHR)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(PositionFormViewModel model, CancellationToken ct) => SaveAsync(null, model, ct);

    [Authorize(Roles = AppRoles.AdminOrHR)]
    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var r = await api.PositionAsync(id, ct);
        if (!r.Ok) return NotFound();
        var p = r.Value!;
        return View("Form", await FillAsync(new PositionFormViewModel
        {
            Id = p.Id, Code = p.Code, Name = p.Name, DepartmentId = p.DepartmentId, IsActive = p.IsActive,
        }, ct));
    }

    [Authorize(Roles = AppRoles.AdminOrHR)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(int id, PositionFormViewModel model, CancellationToken ct) => SaveAsync(id, model, ct);

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var r = await api.DeletePositionAsync(id, ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? "Jabatan dihapus." : r.Error;
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(int? id, PositionFormViewModel model, CancellationToken ct)
    {
        model.Id = id;
        if (!ModelState.IsValid) return View("Form", await FillAsync(model, ct));

        var r = await api.SavePositionAsync(id, model.ToRequest(), ct);
        if (!r.Ok)
        {
            if (r.NotFound) return NotFound();
            ModelState.AddModelError(string.Empty, r.Error ?? "Gagal menyimpan.");
            return View("Form", await FillAsync(model, ct));
        }

        TempData["Success"] = $"Jabatan {r.Value!.Name} disimpan.";
        return RedirectToAction(nameof(Index), new { departmentId = r.Value.DepartmentId });
    }

    private async Task<PositionFormViewModel> FillAsync(PositionFormViewModel model, CancellationToken ct)
    {
        model.Departments = (await api.DepartmentsAsync(includeInactive: true, ct: ct))
            .Where(d => d.IsActive || d.Id == model.DepartmentId)
            .Select(d => new SelectListItem(d.Name, d.Id.ToString()))
            .ToList();
        return model;
    }
}
