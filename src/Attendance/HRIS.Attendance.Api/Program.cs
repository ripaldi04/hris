using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks;
using System.Text;
using System.Text.Json.Serialization;
using HRIS.Attendance.Api.Data;
using HRIS.Attendance.Api.Services;
using HRIS.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("AttendanceDb"),
        sql => sql.EnableRetryOnFailure()));

builder.Services.AddOptions<AttendanceOptions>()
    .Bind(builder.Configuration.GetSection(AttendanceOptions.Section))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<WorkCalendar>();
builder.Services.AddScoped<AttendanceService>();
builder.Services.AddScoped<LeaveService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient<IEmployeeDirectory, HttpEmployeeDirectory>(c =>
{
    var url = builder.Configuration["Services:EmployeeApi"];
    c.BaseAddress = new Uri((string.IsNullOrWhiteSpace(url) ? "http://localhost:5103" : url).TrimEnd('/') + "/");
    c.Timeout = TimeSpan.FromSeconds(10);
});

// Event LeaveReviewed dikirim ke RabbitMQ lewat tabel outbox.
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
builder.Services.AddOpenApi(o => o.UseHrisDefaults("HRIS Attendance API", "Absensi masuk/pulang, rekap bulanan, serta pengajuan dan persetujuan cuti."));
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

public partial class Program;
