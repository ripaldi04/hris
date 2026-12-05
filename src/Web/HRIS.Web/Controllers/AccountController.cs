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

        TokenResponse? tokens;
        try
        {
            tokens = await identity.LoginAsync(model.Email, model.Password, ct);
        }
        catch (HttpRequestException ex)
        {
            log.LogError(ex, "Identity API tidak bisa dihubungi.");
            ModelState.AddModelError(string.Empty, "Layanan login sedang tidak tersedia. Coba lagi sebentar.");
            return View(model);
        }

        if (tokens is null)
        {
            ModelState.AddModelError(string.Empty, "Email atau password salah.");
            return View(model);
        }

        await AuthSession.SignInAsync(HttpContext, tokens, model.RememberMe);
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
    public IActionResult AccessDenied() => View();

    private string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/";
}
