using HRIS.Web.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ApiOptions>(builder.Configuration.GetSection(ApiOptions.Section));

// Kunci enkripsi cookie disimpan di folder agar login tetap berlaku setelah container restart.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("HRIS.Web");
if (!string.IsNullOrWhiteSpace(keysPath))
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "hris.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.LoginPath = "/Account/Login";
        o.LogoutPath = "/Account/Logout";
        o.AccessDeniedPath = "/Account/AccessDenied";
    });
builder.Services.AddAuthorization();

builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<TokenRefresher>();
builder.Services.AddTransient<BearerTokenHandler>();

static void UseBase(IServiceProvider sp, HttpClient c, Func<ApiOptions, string> pick)
{
    var url = pick(sp.GetRequiredService<IOptions<ApiOptions>>().Value).TrimEnd('/') + "/";
    c.BaseAddress = new Uri(url);
    c.Timeout = TimeSpan.FromSeconds(15);
}

builder.Services.AddTransient<ClientInfoHandler>();
builder.Services.AddHttpClient<IdentityClient>((sp, c) => UseBase(sp, c, o => o.IdentityApi))
    .AddHttpMessageHandler<ClientInfoHandler>();
builder.Services.AddHttpClient<AccountApiClient>((sp, c) => UseBase(sp, c, o => o.IdentityApi))
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services.AddHttpClient<UsersApiClient>((sp, c) => UseBase(sp, c, o => o.IdentityApi))
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services.AddHttpClient<EmployeeApiClient>((sp, c) => UseBase(sp, c, o => o.EmployeeApi))
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services.AddHttpClient<AttendanceApiClient>((sp, c) => UseBase(sp, c, o => o.AttendanceApi))
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services.AddHttpClient<PayrollApiClient>((sp, c) => UseBase(sp, c, o => o.PayrollApi))
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services.AddHttpClient<AuditApiClient>((sp, c) => UseBase(sp, c, o => o.AuditApi))
    .AddHttpMessageHandler<BearerTokenHandler>();

builder.Services.AddScoped<DashboardService>();
builder.Services.AddControllersWithViews(o => o.Filters.Add<ApiExceptionFilter>());
builder.Services.AddHealthChecks();

// Di belakang Nginx: percayai header X-Forwarded-* dari proxy.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapHealthChecks("/health");
app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

public partial class Program;
