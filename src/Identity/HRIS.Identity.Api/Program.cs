using HRIS.BuildingBlocks;
using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks.Messaging;
using System.Text;
using HRIS.Identity.Api.Data;
using HRIS.Identity.Api.Domain;
using HRIS.Identity.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("IdentityDb"),
        sql => sql.EnableRetryOnFailure()));

builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.Section))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<MfaService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<LoginHistory>();

// Pelaku aksi untuk audit trail dibaca dari token JWT request (juga mendaftarkan IHttpContextAccessor).
builder.Services.AddAuditContext();
builder.Services.AddOptions<AccountTokenOptions>()
    .Bind(builder.Configuration.GetSection(AccountTokenOptions.Section))
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Email undangan dan reset password dikirim sebagai event lewat outbox ke Notification service.
builder.Services.AddOutboxPublisher<AppDbContext>(builder.Configuration);

// Kunci untuk mengenkripsi rahasia MFA. Di Docker disimpan di volume, supaya tidak hilang saat container dibuat ulang.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("hris-identity");
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            NameClaimType = "name",
            RoleClaimType = TokenService.RoleClaim,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(o => o.UseHrisDefaults("HRIS Identity API", "Login JWT, refresh token, verifikasi dua langkah (MFA), undangan akun, lupa password, serta manajemen user dan role."));
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    // Dokumentasi API: /openapi/v1.json dan halaman Scalar di /scalar.
    app.MapApiDocs();
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

await DbInitializer.InitializeAsync(app.Services);

app.Run();

// Agar project test bisa memakai WebApplicationFactory<Program>.
public partial class Program;
