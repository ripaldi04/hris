using HRIS.Payroll.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Payroll.Api.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    public const string AdminOrHR = "Admin,HR";

    /// <summary>Id user yang login (claim `sub` dari JWT).</summary>
    protected Guid UserId => Guid.Parse(User.FindFirst("sub")!.Value);

    protected string UserName => User.FindFirst("name")?.Value ?? "-";

    protected bool IsAdminOrHr => User.IsInRole("Admin") || User.IsInRole("HR");

    protected IActionResult FromResult<T>(Result<T> result, Func<T, IActionResult>? onOk = null) => result.Kind switch
    {
        ResultKind.Ok => onOk is null ? Ok(result.Value) : onOk(result.Value!),
        ResultKind.NotFound => result.Error is null ? NotFound() : Problem(statusCode: 404, title: result.Error),
        ResultKind.Conflict => Problem(statusCode: 409, title: result.Error),
        ResultKind.Unavailable => Problem(statusCode: 503, title: result.Error),
        _ => Problem(statusCode: 400, title: result.Error),
    };
}
