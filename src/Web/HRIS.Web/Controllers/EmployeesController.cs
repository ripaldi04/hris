using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HRIS.Web.Controllers;

[Authorize(Roles = AppRoles.AdminOrHR)]
public class EmployeesController(EmployeeApiClient api, UsersApiClient users) : Controller
{
    public async Task<IActionResult> Index(string? search, int? departmentId, string? status, int page = 1, CancellationToken ct = default)
    {
        var model = new EmployeeListViewModel
        {
            Search = search,
            DepartmentId = departmentId,
            Status = status,
            Result = await api.EmployeesAsync(search, departmentId, status, Math.Max(1, page), ct: ct),
            Departments = (await api.DepartmentsAsync(includeInactive: true, ct: ct))
                .Select(d => new SelectListItem(d.Name, d.Id.ToString(), d.Id == departmentId)).ToList(),
        };
        return View(model);
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        var r = await api.EmployeeAsync(id, ct);
        return r.Ok ? View(r.Value) : NotFound();
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct) =>
        View("Form", await FillListsAsync(new EmployeeFormViewModel { HireDate = DateOnly.FromDateTime(DateTime.Today) }, ct));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(EmployeeFormViewModel model, CancellationToken ct) => SaveAsync(null, model, ct);

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var r = await api.EmployeeAsync(id, ct);
        return r.Ok ? View("Form", await FillListsAsync(EmployeeFormViewModel.From(r.Value!), ct)) : NotFound();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(Guid id, EmployeeFormViewModel model, CancellationToken ct) => SaveAsync(id, model, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(Guid id, string status, CancellationToken ct)
    {
        var r = await api.SetStatusAsync(id, status, ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok
            ? $"Status diubah menjadi {EmploymentStatuses.Label(status)}."
            : r.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<IActionResult> SaveAsync(Guid? id, EmployeeFormViewModel model, CancellationToken ct)
    {
        model.Id = id;
        if (!ModelState.IsValid)
            return View("Form", await FillListsAsync(model, ct));

        var r = await api.SaveEmployeeAsync(id, model.ToRequest(), ct);
        if (!r.Ok)
        {
            if (r.NotFound) return NotFound();
            ModelState.AddModelError(string.Empty, r.Error ?? "Gagal menyimpan.");
            return View("Form", await FillListsAsync(model, ct));
        }

        TempData["Success"] = id is null
            ? $"Karyawan {r.Value!.FullName} ditambahkan dengan nomor {r.Value.EmployeeNumber}."
            : "Perubahan disimpan.";
        return RedirectToAction(nameof(Details), new { id = r.Value!.Id });
    }

    private async Task<EmployeeFormViewModel> FillListsAsync(EmployeeFormViewModel model, CancellationToken ct)
    {
        var departments = await api.DepartmentsAsync(includeInactive: true, ct: ct);
        model.Departments = departments
            .Where(d => d.IsActive || d.Id == model.DepartmentId)
            .Select(d => new SelectListItem(d.Name, d.Id.ToString()))
            .ToList();

        model.Positions = (await api.PositionsAsync(includeInactive: true, ct: ct))
            .Where(p => p.IsActive || p.Id == model.PositionId)
            .ToList();

        model.Users = (await users.ListAsync(ct))
            .Where(u => u.IsActive || u.Id == model.UserId)
            .Select(u => new SelectListItem($"{u.Email} ({string.Join(", ", u.Roles)})", u.Id.ToString()))
            .ToList();

        return model;
    }
}
