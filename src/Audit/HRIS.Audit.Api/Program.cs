using System.Text;
using HRIS.Audit.Api.Data;
using HRIS.Audit.Api.Services;
using HRIS.BuildingBlocks;
using HRIS.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("AuditDb"),
        sql => sql.EnableRetryOnFailure()));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<AuditRecorder>();
builder.Services.AddScoped<AuditReader>();

// Consumer event audit.recorded dari semua service.
builder.Services.AddRabbitMq(builder.Configuration);
builder.Services.AddHostedService<RabbitMqConsumer>();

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

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(o => o.UseHrisDefaults("HRIS Audit API",
    "Log aktivitas (audit trail) dari semua service: siapa mengubah apa, kapan, dan nilai sebelum/sesudahnya. Catatan tidak bisa diubah atau dihapus."));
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

// Migration dijalankan sebelum consumer mulai menerima pesan.
if (app.Environment.EnvironmentName != "Testing")
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.Run();

public partial class Program;
