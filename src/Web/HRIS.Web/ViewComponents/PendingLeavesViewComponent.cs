using HRIS.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Web.ViewComponents;

/// <summary>
/// Ikon lonceng di bar atas: jumlah pengajuan cuti yang menunggu persetujuan (khusus Admin dan HR).
/// Bila Attendance API sedang tidak bisa dihubungi, lonceng tetap tampil tanpa angka.
/// </summary>
public class PendingLeavesViewComponent(AttendanceApiClient api, ILogger<PendingLeavesViewComponent> logger) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        int? pending = null;
        try
        {
            pending = (await api.LeavesAsync("Pending", 1, HttpContext.RequestAborted, pageSize: 1)).TotalCount;
        }
        // Dipanggil saat layout dirender (di luar filter exception controller), jadi semua error API ditangani di sini.
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ApiForbiddenException or SessionExpiredException)
        {
            logger.LogWarning(ex, "Jumlah cuti yang menunggu persetujuan tidak bisa diambil");
        }
        return View(pending);
    }
}
