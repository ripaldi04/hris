using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks;
using System.Text;
using System.Text.Json.Serialization;
using HRIS.BuildingBlocks.Messaging;
using HRIS.Payroll.Api.Data;
using HRIS.Payroll.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("PayrollDb"),
        sql => sql.EnableRetryOnFailure()));

builder.Services.AddOptions<PayrollOptions>()
    .Bind(builder.Configuration.GetSection(PayrollOptions.Section))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new PayrollCalculator(sp.GetRequiredService<IOptions<PayrollOptions>>().Value));
builder.Services.AddScoped<SalaryService>();
builder.Services.AddScoped<PayrollService>();

// Data karyawan dan absensi diambil dengan token user yang sedang login (Admin/HR).
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<ForwardAuthorizationHandler>();
builder.Services.AddHttpClient<IEmployeeClient, HttpEmployeeClient>(c => Configure(c, "EmployeeApi", "http://localhost:5103"))
    .AddHttpMessageHandler<ForwardAuthorizationHandler>();
builder.Services.AddHttpClient<IAttendanceClient, HttpAttendanceClient>(c => Configure(c, "AttendanceApi", "http://localhost:5105"))
    .AddHttpMessageHandler<ForwardAuthorizationHandler>();

// Event PayslipIssued dikirim ke RabbitMQ lewat tabel outbox.
builder.Services.AddOutboxPublisher<AppDbContext>(builder.Configuration);
builder.Services.AddAuditContext();

// Token dibuat oleh Identity service. Service ini hanya memvalidasi dengan kunci yang sama.
var jwt = builder.Configuration.GetSection("Jwt");
var jwtKey = jwt["Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
    throw new InvalidOperationException("Jwt:Key wajib diisi, minimal 32 karakter.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt["Issuer"] ?? "hris-identity",
            ValidAudience = jwt["Audience"] ?? "hris",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            NameClaimType = "name",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(o => o.UseHrisDefaults("HRIS Payroll API", "Profil gaji, proses penggajian bulanan, dan slip gaji."));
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

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.Run();

void Configure(HttpClient c, string name, string fallback)
{
    var url = builder.Configuration[$"Services:{name}"];
    c.BaseAddress = new Uri((string.IsNullOrWhiteSpace(url) ? fallback : url).TrimEnd('/') + "/");
    c.Timeout = TimeSpan.FromSeconds(15);
}

public partial class Program;
