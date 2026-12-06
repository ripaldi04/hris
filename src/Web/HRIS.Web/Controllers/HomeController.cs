using System.Diagnostics;
using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Web.Controllers;

[Authorize]
public class HomeController(EmployeeApiClient api, DashboardService dashboard) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var model = new DashboardViewModel();
        if (User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.HR))
        {
            model.Manager = await dashboard.ManagerAsync(ct);
        }
        else
        {
            model.Employee = await dashboard.EmployeeAsync(ct);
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
