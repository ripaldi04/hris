using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Web.Controllers;

/// <summary>Log aktivitas (siapa mengubah apa) dan riwayat login semua akun. Khusus Admin.</summary>
[Authorize(Roles = AppRoles.Admin)]
public class ActivityController(AuditApiClient audit, UsersApiClient users) : Controller
{
    private static readonly TimeZoneInfo Office = TimeZoneInfo.FindSystemTimeZoneById("Asia/Jakarta");

    public async Task<IActionResult> Index(
        string? tab, string? search, string? group, string? result, DateOnly? from, DateOnly? to, int page = 1, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        // Tanggal di form dalam WIB; API memakai UTC dengan batas akhir eksklusif (sampai akhir hari "to").
        var fromUtc = from is null ? (DateTime?)null : ToUtc(from.Value);
        var toUtc = to is null ? (DateTime?)null : ToUtc(to.Value.AddDays(1));

        if (tab == ActivityViewModel.LoginsTab)
        {
            bool? succeeded = result switch { "failed" => false, "success" => true, _ => null };
            var r = await users.LoginsAsync(search, succeeded, fromUtc, toUtc, page, ct: ct);
            return View(new ActivityViewModel
            {
                Tab = ActivityViewModel.LoginsTab, Search = search, Result = result, From = from, To = to,
                Logins = r.Value, Error = r.Ok ? null : r.Error,
            });
        }

        var validGroup = AuditLabels.ActionGroups.Any(g => g.Value == group) ? group : null;
        var changes = await audit.ListAsync(search, validGroup, fromUtc, toUtc, page, ct: ct);
        return View(new ActivityViewModel
        {
            Tab = ActivityViewModel.ChangesTab, Search = search, Group = validGroup, From = from, To = to,
            Changes = changes?.Value,
            Error = changes is null ? "Log aktivitas sedang tidak bisa dimuat. Coba lagi sebentar lagi." : changes.Ok ? null : changes.Error,
        });
    }

    private static DateTime ToUtc(DateOnly date) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), Office);
}
