using HRIS.Attendance.Api.Contracts;
using HRIS.Attendance.Api.Domain;
using HRIS.Attendance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Attendance.Api.Controllers;

/// <summary>Pengajuan cuti oleh karyawan, dan persetujuan oleh Admin/HR.</summary>
[Route("leaves")]
[Authorize]
public class LeavesController(LeaveService leaves, WorkCalendar calendar) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(LeaveCreateRequest req, CancellationToken ct) =>
        FromResult(await leaves.CreateAsync(UserId, req, ct), l => Created($"leaves/{l.Id}", l));

    [HttpGet("me")]
    public Task<List<LeaveResponse>> Mine(CancellationToken ct) => leaves.MineAsync(UserId, ct);

    [HttpGet("balance")]
    public Task<LeaveBalanceResponse> Balance([FromQuery] int? year, CancellationToken ct) =>
        leaves.BalanceAsync(UserId, year ?? calendar.Today.Year, ct);

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct) =>
        FromResult(await leaves.CancelAsync(UserId, id, ct));

    [Authorize(Roles = AdminOrHR)]
    [HttpGet]
    public Task<PagedResult<LeaveResponse>> List(
        [FromQuery] LeaveStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        leaves.ListAsync(status, page, pageSize, ct);

    [Authorize(Roles = AdminOrHR)]
    [HttpPost("{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, LeaveReviewRequest req, CancellationToken ct) =>
        FromResult(await leaves.ReviewAsync(UserId, UserName, id, approve: true, req.Note, ct));

    [Authorize(Roles = AdminOrHR)]
    [HttpPost("{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id, LeaveReviewRequest req, CancellationToken ct) =>
        FromResult(await leaves.ReviewAsync(UserId, UserName, id, approve: false, req.Note, ct));
}
