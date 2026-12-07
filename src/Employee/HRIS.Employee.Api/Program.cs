using HRIS.BuildingBlocks;
using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks.Messaging;
using System.Text;
using System.Text.Json.Serialization;
using HRIS.Employee.Api.Data;
using HRIS.Employee.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("EmployeeDb"),
        sql => sql.EnableRetryOnFailure()));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<OrganizationService>();
builder.Services.AddScoped<EmployeeService>();

// Catatan audit dikirim lewat outbox ke RabbitMQ, lalu disimpan Audit service.
builder.Services.AddAuditContext();
builder.Services.AddOutboxPublisher<AppDbContext>(builder.Configuration);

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
builder.Services.AddOpenApi(o => o.UseHrisDefaults("HRIS Employee API", "Data karyawan, departemen, dan jabatan."));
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

public partial class Program;
