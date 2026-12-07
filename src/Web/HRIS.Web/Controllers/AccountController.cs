using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Web.Controllers;

public class AccountController(IdentityClient identity, ILogger<AccountController> log) : Controller
{
    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl, bool expired = false)
    {
        if (User.Identity?.IsAuthenticated == true)
            return LocalRedirect(SafeReturnUrl(returnUrl));

        if (expired)
            ViewData["Info"] = "Sesi Anda sudah habis. Silakan login lagi.";
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(model);

        LoginReply? reply;
        try
        {
            reply = await identity.LoginAsync(model.Email, model.Password, ct);
        }
        catch (HttpRequestException ex)
        {
            log.LogError(ex, "Identity API tidak bisa dihubungi.");
            ModelState.AddModelError(string.Empty, "Layanan login sedang tidak tersedia. Coba lagi sebentar.");
            return View(model);
        }

        if (reply is null)
        {
            ModelState.AddModelError(string.Empty, "Email atau password salah.");
            return View(model);
        }

        if (reply.MfaRequired)
        {
            // Password benar, tinggal kode MFA. Token MFA hanya berlaku 5 menit dan hanya bisa dipakai di /auth/mfa/verify.
            ModelState.Clear();
            return View("Mfa", new MfaLoginViewModel
            {
                MfaToken = reply.MfaToken!,
                RememberMe = model.RememberMe,
                ReturnUrl = model.ReturnUrl,
            });
        }

        await AuthSession.SignInAsync(HttpContext, reply.ToTokens(), model.RememberMe);
        return LocalRedirect(SafeReturnUrl(model.ReturnUrl));
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Mfa(MfaLoginViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(model);

        ApiResult<TokenResponse> result;
        try
        {
            result = await identity.VerifyMfaAsync(model.MfaToken, model.Code, ct);
        }
        catch (HttpRequestException ex)
        {
            log.LogError(ex, "Identity API tidak bisa dihubungi.");
            ModelState.AddModelError(string.Empty, "Layanan login sedang tidak tersedia. Coba lagi sebentar.");
            return View(model);
        }

        if (result.Status == System.Net.HttpStatusCode.Unauthorized)
        {
            ViewData["Info"] = result.Error;
            return View(nameof(Login), new LoginViewModel { ReturnUrl = model.ReturnUrl, RememberMe = model.RememberMe });
        }
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "Kode salah.");
            ModelState.Remove(nameof(model.Code)); // supaya kolom kode dikosongkan
            model.Code = string.Empty;
            return View(model);
        }

        await AuthSession.SignInAsync(HttpContext, result.Value!, model.RememberMe);
        return LocalRedirect(SafeReturnUrl(model.ReturnUrl));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var refresh = await HttpContext.GetTokenAsync(AuthSession.RefreshToken);
        if (refresh is not null)
        {
            try { await identity.LogoutAsync(refresh, ct); }
            catch (HttpRequestException ex) { log.LogWarning(ex, "Gagal mencabut refresh token saat logout."); }
        }

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(model);

        try
        {
            await identity.ForgotPasswordAsync(model.Email, ct);
        }
        catch (HttpRequestException ex)
        {
            log.LogError(ex, "Identity API tidak bisa dihubungi.");
            ModelState.AddModelError(string.Empty, "Layanan sedang tidak tersedia. Coba lagi sebentar.");
            return View(model);
        }

        // Pesannya sama untuk email terdaftar maupun tidak, supaya halaman ini tidak bisa dipakai menebak email.
        ViewData["Sent"] = true;
        return View(model);
    }

    /// <summary>Halaman dari tautan email: undangan akun baru atau lupa password.</summary>
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> SetPassword(string? token, CancellationToken ct)
    {
        NoReferrer();
        var model = new SetPasswordViewModel { Token = token ?? string.Empty };
        if (!string.IsNullOrWhiteSpace(token))
            model.Info = (await identity.CheckTokenAsync(token, ct)).Value;
        return View(model);
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetPassword(SetPasswordViewModel model, CancellationToken ct)
    {
        NoReferrer();
        model.Info = string.IsNullOrWhiteSpace(model.Token) ? null : (await identity.CheckTokenAsync(model.Token, ct)).Value;
        if (model.Info is null || !ModelState.IsValid)
            return View(model);

        var result = await identity.SetPasswordAsync(model.Token, model.NewPassword, ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "Password gagal disimpan.");
            return View(model);
        }

        // Kalau sedang login dengan akun lain di browser ini, keluar dulu supaya tidak tertukar.
        if (User.Identity?.IsAuthenticated == true)
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        TempData["Success"] = model.Info.IsInvitation
            ? "Akun Anda sudah aktif. Silakan masuk dengan password yang baru dibuat."
            : "Password sudah diganti. Silakan masuk dengan password baru.";
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    public IActionResult AccessDenied() => View();

    /// <summary>Alamat halaman berisi token; jangan ikut terkirim sebagai Referer ke situs lain.</summary>
    private void NoReferrer() => Response.Headers["Referrer-Policy"] = "no-referrer";

    private string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/";
}
