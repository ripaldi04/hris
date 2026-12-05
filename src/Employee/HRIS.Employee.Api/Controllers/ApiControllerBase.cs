using HRIS.Employee.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Employee.Api.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    public static class Roles
    {
        public const string Admin = "Admin";
        public const string HR = "HR";
        public const string AdminOrHR = $"{Admin},{HR}";
    }

    protected IActionResult FromResult<T>(Result<T> result, Func<T, IActionResult>? onOk = null) => result.Kind switch
    {
        ResultKind.Ok => onOk is null ? Ok(result.Value) : onOk(result.Value!),
        ResultKind.NotFound => NotFound(),
        ResultKind.Conflict => Problem(statusCode: 409, title: result.Error),
        _ => Problem(statusCode: 400, title: result.Error),
    };
}
