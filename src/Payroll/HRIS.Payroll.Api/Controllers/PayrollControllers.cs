using HRIS.Payroll.Api.Contracts;
using HRIS.Payroll.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Payroll.Api.Controllers;

/// <summary>Komponen gaji tetap per karyawan.</summary>
[Route("salaries")]
[Authorize(Roles = AdminOrHR)]
public class SalariesController(SalaryService salaries) : ApiControllerBase
{
    [HttpGet]
    public Task<List<SalaryResponse>> List(CancellationToken ct) => salaries.ListAsync(ct);

    [HttpGet("{employeeId:guid}")]
    public async Task<IActionResult> Get(Guid employeeId, CancellationToken ct) =>
        await salaries.GetAsync(employeeId, ct) is { } s ? Ok(s) : NotFound();

    [HttpPut("{employeeId:guid}")]
    public async Task<IActionResult> Upsert(Guid employeeId, SalaryRequest req, CancellationToken ct) =>
        FromResult(await salaries.UpsertAsync(employeeId, req, UserName, ct));
}

/// <summary>Penggajian per periode.</summary>
[Route("runs")]
[Authorize(Roles = AdminOrHR)]
public class RunsController(PayrollService payroll) : ApiControllerBase
{
    [HttpGet]
    public Task<List<RunResponse>> List(CancellationToken ct) => payroll.ListRunsAsync(ct);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        await payroll.GetRunAsync(id, ct) is { } r ? Ok(r) : NotFound();

    /// <summary>Hitung gaji satu periode (membuat draft, atau menghitung ulang draft yang ada).</summary>
    [HttpPost]
    public async Task<IActionResult> Create(CreateRunRequest req, CancellationToken ct) =>
        FromResult(await payroll.CreateRunAsync(req.Year, req.Month, UserName, ct));

    /// <summary>Kunci penggajian. Slip gaji terlihat oleh karyawan dan email dikirim lewat RabbitMQ.</summary>
    [HttpPost("{id:guid}/finalize")]
    public async Task<IActionResult> Finalize(Guid id, CancellationToken ct) =>
        FromResult(await payroll.FinalizeAsync(id, UserName, ct));
}

/// <summary>Slip gaji.</summary>
[Route("payslips")]
[Authorize]
public class PayslipsController(PayrollService payroll) : ApiControllerBase
{
    [HttpGet("me")]
    public Task<List<PayslipResponse>> Mine(CancellationToken ct) => payroll.MineAsync(UserId, ct);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        await payroll.GetPayslipAsync(id, UserId, IsAdminOrHr, ct) is { } p ? Ok(p) : NotFound();
}
