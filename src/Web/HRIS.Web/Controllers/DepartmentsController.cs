using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Web.Controllers;

[Authorize]
public class DepartmentsController(EmployeeApiClient api) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var canEdit = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.HR);
        return View(await api.DepartmentsAsync(includeInactive: canEdit, ct: ct));
    }

    [Authorize(Roles = AppRoles.AdminOrHR)]
    [HttpGet]
    public IActionResult Create() => View("Form", new DepartmentFormViewModel());

    [Authorize(Roles = AppRoles.AdminOrHR)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(DepartmentFormViewModel model, CancellationToken ct) => SaveAsync(null, model, ct);

    [Authorize(Roles = AppRoles.AdminOrHR)]
    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var r = await api.DepartmentAsync(id, ct);
        if (!r.Ok) return NotFound();
        var d = r.Value!;
        return View("Form", new DepartmentFormViewModel { Id = d.Id, Code = d.Code, Name = d.Name, IsActive = d.IsActive });
    }

    [Authorize(Roles = AppRoles.AdminOrHR)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(int id, DepartmentFormViewModel model, CancellationToken ct) => SaveAsync(id, model, ct);

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var r = await api.DeleteDepartmentAsync(id, ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? "Departemen dihapus." : r.Error;
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(int? id, DepartmentFormViewModel model, CancellationToken ct)
    {
        model.Id = id;
        if (!ModelState.IsValid) return View("Form", model);

        var r = await api.SaveDepartmentAsync(id, model.ToRequest(), ct);
        if (!r.Ok)
        {
            if (r.NotFound) return NotFound();
            ModelState.AddModelError(string.Empty, r.Error ?? "Gagal menyimpan.");
            return View("Form", model);
        }

        TempData["Success"] = $"Departemen {r.Value!.Name} disimpan.";
        return RedirectToAction(nameof(Index));
    }
}
