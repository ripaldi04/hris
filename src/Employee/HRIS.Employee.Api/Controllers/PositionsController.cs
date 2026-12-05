using HRIS.Employee.Api.Contracts;
using HRIS.Employee.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Employee.Api.Controllers;

/// <summary>Jabatan. Semua user yang login boleh melihat; hanya Admin dan HR yang boleh mengubah.</summary>
[Route("positions")]
[Authorize]
public class PositionsController(OrganizationService org) : ApiControllerBase
{
    [HttpGet]
    public Task<List<PositionResponse>> List(
        [FromQuery] int? departmentId, [FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        org.ListPositionsAsync(departmentId, includeInactive, ct);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var pos = await org.GetPositionAsync(id, ct);
        return pos is null ? NotFound() : Ok(pos);
    }

    [Authorize(Roles = Roles.AdminOrHR)]
    [HttpPost]
    public async Task<IActionResult> Create(PositionRequest req, CancellationToken ct) =>
        FromResult(await org.SavePositionAsync(null, req, ct),
            p => CreatedAtAction(nameof(Get), new { id = p.Id }, p));

    [Authorize(Roles = Roles.AdminOrHR)]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, PositionRequest req, CancellationToken ct) =>
        FromResult(await org.SavePositionAsync(id, req, ct));

    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        FromResult(await org.DeletePositionAsync(id, ct), _ => NoContent());
}
