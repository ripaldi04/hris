using System.Diagnostics;
using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Web.Controllers;

[Authorize]
public class HomeController(EmployeeApiClient api) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var model = new DashboardViewModel();

        if (User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.HR))
        {
            // Panggilan berurutan: token cukup diperbarui sekali di awal request.
            model.TotalEmployees = (await api.EmployeesAsync(null, null, null, 1, 1, ct)).TotalCount;
            model.ActiveEmployees = (await api.EmployeesAsync(null, null, "Active", 1, 1, ct)).TotalCount;
            model.OnLeaveEmployees = (await api.EmployeesAsync(null, null, "OnLeave", 1, 1, ct)).TotalCount;
            model.Departments = await api.DepartmentsAsync(ct: ct);
        }
        else
        {
            var me = await api.MeAsync(ct);
            model.Me = me.Ok ? me.Value : null;
        }

        return View(model);
    }

    /// <summary>Profil karyawan milik akun yang login.</summary>
    public async Task<IActionResult> Profile(CancellationToken ct)
    {
        var me = await api.MeAsync(ct);
        return View(me.Ok ? me.Value : null);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
