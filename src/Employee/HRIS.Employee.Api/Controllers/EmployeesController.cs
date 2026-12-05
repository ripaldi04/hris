using HRIS.Employee.Api.Contracts;
using HRIS.Employee.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Employee.Api.Controllers;

/// <summary>Data karyawan. Admin dan HR mengelola semua data; karyawan hanya melihat datanya sendiri lewat /employees/me.</summary>
[Route("employees")]
[Authorize]
public class EmployeesController(EmployeeService employees) : ApiControllerBase
{
    [Authorize(Roles = Roles.AdminOrHR)]
    [HttpGet]
    public Task<PagedResult<EmployeeResponse>> List([FromQuery] EmployeeQuery query, CancellationToken ct) =>
        employees.ListAsync(query, ct);

    [Authorize(Roles = Roles.AdminOrHR)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var emp = await employees.GetAsync(id, ct);
        return emp is null ? NotFound() : Ok(emp);
    }

    /// <summary>Data karyawan milik user yang sedang login (dicocokkan lewat claim `sub`).</summary>
    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var userId))
            return Unauthorized();

        var emp = await employees.GetByUserIdAsync(userId, ct);
        return emp is null
            ? Problem(statusCode: 404, title: "Akun ini belum terhubung ke data karyawan.")
            : Ok(emp);
    }

    [Authorize(Roles = Roles.AdminOrHR)]
    [HttpPost]
    public async Task<IActionResult> Create(EmployeeRequest req, CancellationToken ct) =>
        FromResult(await employees.CreateAsync(req, ct),
            e => CreatedAtAction(nameof(Get), new { id = e.Id }, e));

    [Authorize(Roles = Roles.AdminOrHR)]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, EmployeeRequest req, CancellationToken ct) =>
        FromResult(await employees.UpdateAsync(id, req, ct));

    /// <summary>Ubah status kepegawaian (Active, OnLeave, Resigned, Terminated). Data karyawan tidak pernah dihapus.</summary>
    [Authorize(Roles = Roles.AdminOrHR)]
    [HttpPut("{id:guid}/status")]
    public async Task<IActionResult> SetStatus(Guid id, SetStatusRequest req, CancellationToken ct) =>
        FromResult(await employees.SetStatusAsync(id, req.Status, ct));
}
