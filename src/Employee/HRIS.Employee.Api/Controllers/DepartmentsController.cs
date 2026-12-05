using HRIS.Employee.Api.Contracts;
using HRIS.Employee.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Employee.Api.Controllers;

/// <summary>Departemen. Semua user yang login boleh melihat; hanya Admin dan HR yang boleh mengubah.</summary>
[Route("departments")]
[Authorize]
public class DepartmentsController(OrganizationService org) : ApiControllerBase
{
    [HttpGet]
    public Task<List<DepartmentResponse>> List([FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        org.ListDepartmentsAsync(includeInactive, ct);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var dept = await org.GetDepartmentAsync(id, ct);
        return dept is null ? NotFound() : Ok(dept);
    }

    [Authorize(Roles = Roles.AdminOrHR)]
    [HttpPost]
    public async Task<IActionResult> Create(DepartmentRequest req, CancellationToken ct) =>
        FromResult(await org.SaveDepartmentAsync(null, req, ct),
            d => CreatedAtAction(nameof(Get), new { id = d.Id }, d));

    [Authorize(Roles = Roles.AdminOrHR)]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, DepartmentRequest req, CancellationToken ct) =>
        FromResult(await org.SaveDepartmentAsync(id, req, ct));

    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        FromResult(await org.DeleteDepartmentAsync(id, ct), _ => NoContent());
}
