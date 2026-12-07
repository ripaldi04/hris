using HRIS.Audit.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Audit.Api.Controllers;

/// <summary>Log aktivitas (audit trail): siapa melakukan apa, kapan, dan apa yang berubah. Hanya bisa dibaca.</summary>
[ApiController]
[Route("audit")]
public class AuditController(AuditReader reader) : ControllerBase
{
    /// <summary>Semua aktivitas, terbaru dulu. Khusus Admin.</summary>
    /// <remarks>
    /// Contoh: <c>?action=salary.updated</c>, <c>?action=user.</c> (semua aksi akun), <c>?service=payroll</c>,
    /// <c>?actorId=...</c>, <c>?search=Agus</c>. Maksimal 100 per halaman.
    /// </remarks>
    [Authorize(Roles = "Admin")]
    [HttpGet]
    [ProducesResponseType<PagedResult<AuditLogResponse>>(StatusCodes.Status200OK)]
    public Task<PagedResult<AuditLogResponse>> List([FromQuery] AuditQuery query, CancellationToken ct) =>
        reader.SearchAsync(query, ct);

    /// <summary>Riwayat perubahan yang terkait satu karyawan (data diri, status, gaji, cuti). Admin dan HR.</summary>
    [Authorize(Roles = "Admin,HR")]
    [HttpGet("employee/{employeeId:guid}")]
    [ProducesResponseType<PagedResult<AuditLogResponse>>(StatusCodes.Status200OK)]
    public Task<PagedResult<AuditLogResponse>> ForEmployee(
        Guid employeeId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        reader.SearchAsync(new AuditQuery(EmployeeId: employeeId, Page: page, PageSize: pageSize), ct);
}
