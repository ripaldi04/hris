using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QRCoder;

namespace HRIS.Web.Controllers;

/// <summary>Keamanan akun: verifikasi dua langkah (MFA) dengan aplikasi authenticator, dan riwayat login sendiri.</summary>
[Authorize]
public class SecurityController(AccountApiClient account) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var status = await account.MfaStatusAsync(ct);
        return View(await ModelAsync(status, ct));
    }

    /// <summary>Membuat rahasia baru lalu menampilkan QR code untuk dipindai.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Setup(CancellationToken ct)
    {
        var r = await account.MfaSetupAsync(ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Index));
        }
        return View(WithQr(new MfaSetupViewModel { Secret = r.Value!.Secret, OtpAuthUri = r.Value.OtpAuthUri }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Enable(MfaSetupViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(nameof(Setup), WithQr(model));

        var r = await account.MfaEnableAsync(model.Code, ct);
        if (!r.Ok)
        {
            ModelState.AddModelError(string.Empty, r.Error ?? "Kode salah.");
            ModelState.Remove(nameof(model.Code)); // supaya kolom kode dikosongkan
            model.Code = string.Empty;
            return View(nameof(Setup), WithQr(model));
        }

        TempData["Success"] = "Verifikasi dua langkah sudah aktif.";
        return View("RecoveryCodes", r.Value!.RecoveryCodes);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecoveryCodes([Bind(Prefix = "Regenerate")] MfaCodeViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return await IndexWithErrorAsync(null, ct);

        var r = await account.MfaRecoveryCodesAsync(model.Code, ct);
        if (!r.Ok)
            return await IndexWithErrorAsync(r.Error, ct);

        TempData["Success"] = "Kode cadangan baru sudah dibuat. Kode lama tidak berlaku lagi.";
        return View(r.Value!.RecoveryCodes);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Disable([Bind(Prefix = "Disable")] MfaDisableViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return await IndexWithErrorAsync(null, ct);

        var r = await account.MfaDisableAsync(model.Password, model.Code, ct);
        if (!r.Ok)
            return await IndexWithErrorAsync(r.Error, ct);

        TempData["Success"] = "Verifikasi dua langkah sudah dinonaktifkan.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> IndexWithErrorAsync(string? error, CancellationToken ct)
    {
        if (error is not null)
        {
            ModelState.Clear(); // kolom kode dikosongkan lagi
            ModelState.AddModelError(string.Empty, error);
        }
        var status = await account.MfaStatusAsync(ct);
        return View(nameof(Index), await ModelAsync(status, ct));
    }

    private async Task<SecurityViewModel> ModelAsync(MfaStatusDto status, CancellationToken ct) => new()
    {
        Enabled = status.Enabled,
        RecoveryCodesLeft = status.RecoveryCodesLeft,
        Logins = await account.LoginsAsync(10, ct),
    };

    private static MfaSetupViewModel WithQr(MfaSetupViewModel model)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(model.OtpAuthUri, QRCodeGenerator.ECCLevel.M);
        model.QrSvg = new SvgQRCode(data).GetGraphic(new System.Drawing.Size(220, 220), sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute);
        return model;
    }
}
