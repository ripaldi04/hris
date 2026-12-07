using HRIS.Identity.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Identity.Api.Data;

/// <summary>
/// Menjalankan migration dan membuat akun Admin pertama bila belum ada user sama sekali.
/// Email dan password Admin diambil dari konfigurasi Seed:AdminEmail dan Seed:AdminPassword.
/// </summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var log = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DbInitializer));

        // Migration hanya untuk database relasional (SQL Server). Integration test memakai database InMemory.
        if (db.Database.IsRelational())
            await db.Database.MigrateAsync(ct);
        else
            await db.Database.EnsureCreatedAsync(ct);

        if (await db.Users.AnyAsync(ct))
            return;

        var email = config["Seed:AdminEmail"]?.Trim().ToLowerInvariant();
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            log.LogWarning("Belum ada user dan Seed:AdminEmail/Seed:AdminPassword kosong. Akun Admin tidak dibuat.");
            return;
        }

        var adminRole = await db.Roles.SingleAsync(r => r.Name == Roles.Admin, ct);
        var admin = new User { Email = email, FullName = "Administrator", ActivatedAt = DateTime.UtcNow };
        admin.PasswordHash = hasher.HashPassword(admin, password);
        admin.UserRoles.Add(new UserRole { Role = adminRole });

        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Akun Admin pertama dibuat: {Email}", email);
    }
}
