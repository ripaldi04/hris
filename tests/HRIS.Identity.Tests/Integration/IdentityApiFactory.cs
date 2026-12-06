using System.Net.Http.Headers;
using System.Net.Http.Json;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HRIS.Identity.Tests.Integration;

/// <summary>
/// Menjalankan Identity API sungguhan di memori (pipeline HTTP, routing, auth JWT, validasi, controller),
/// hanya SQL Server yang diganti database InMemory.
/// </summary>
public class IdentityApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@integration.test";
    public const string AdminPassword = "Integrasi_Admin_123";

    private readonly string _dbName = "identity-it-" + Guid.NewGuid();

    /// <summary>Dokumentasi API (OpenAPI dan Scalar) hanya dipasang di Development.</summary>
    protected virtual string Environment => "Testing";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environment);
        // UseSetting (bukan ConfigureAppConfiguration) supaya terbaca saat Program.cs membaca konfigurasi JWT.
        builder.UseSetting("Jwt:Key", "kunci-integration-test-minimal-32-karakter!");
        builder.UseSetting("Seed:AdminEmail", AdminEmail);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(_dbName));
        });
    }

    public async Task<string> LoginAsync(string email, string password)
    {
        var r = await CreateClient().PostAsJsonAsync("/auth/login", new { email, password });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
    }

    public async Task<HttpClient> CreateClientAsAsync(string email, string password)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(email, password));
        return client;
    }

    /// <summary>Membuat user baru lewat API (sebagai Admin). Email dibuat unik supaya tes tidak saling ganggu.</summary>
    public async Task<(Guid Id, string Email)> CreateUserAsync(string role = "Employee", string password = "Rahasia_Tes_123")
    {
        var admin = await CreateClientAsAsync(AdminEmail, AdminPassword);
        var email = $"user.{Guid.NewGuid():N}@integration.test";
        var r = await admin.PostAsJsonAsync("/users", new { email, fullName = "User Integrasi", password, roles = new[] { role } });
        r.EnsureSuccessStatusCode();
        var user = (await r.Content.ReadFromJsonAsync<UserResponse>())!;
        return (user.Id, email);
    }
}

public class DevelopmentIdentityApiFactory : IdentityApiFactory
{
    protected override string Environment => "Development";
}
