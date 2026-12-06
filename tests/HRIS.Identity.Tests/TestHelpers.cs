using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Data;
using HRIS.Identity.Api.Domain;
using HRIS.Identity.Api.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HRIS.Identity.Tests;

public class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>Merangkai service Identity di atas database in-memory untuk satu test.</summary>
public sealed class TestContext : IDisposable
{
    public const string Password = "Rahasia_123";

    public ManualClock Clock { get; } = new(new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.Zero));
    public JwtOptions Jwt { get; } = new() { Key = new string('k', 48), AccessTokenMinutes = 15, RefreshTokenDays = 7 };
    public AppDbContext Db { get; }
    public IPasswordHasher<User> Hasher { get; } = new PasswordHasher<User>();
    public TokenService Tokens { get; }
    public AuthService Auth { get; }
    public UserService Users { get; }
    public MfaService Mfa { get; }

    public TestContext()
    {
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        Db.Database.EnsureCreated(); // memasukkan seed role Admin, HR, Employee

        Tokens = new TokenService(Options.Create(Jwt), Clock);
        Auth = new AuthService(Db, Tokens, Hasher, Clock);
        Users = new UserService(Db, Hasher, Auth, Clock);
        Mfa = new MfaService(Db, Auth, Tokens, Hasher, new EphemeralDataProtectionProvider(), Clock);
    }

    public async Task<User> AddUserAsync(string email = "budi@hris.test", string role = Roles.Employee, bool active = true)
    {
        var r = await Db.Roles.SingleAsync(x => x.Name == role);
        var user = new User { Email = email, FullName = "Budi", IsActive = active };
        user.PasswordHash = Hasher.HashPassword(user, Password);
        user.UserRoles.Add(new UserRole { Role = r });
        Db.Users.Add(user);
        await Db.SaveChangesAsync();
        return user;
    }

    /// <summary>Login tanpa MFA: langsung mengembalikan token.</summary>
    public async Task<TokenResponse?> LoginAsync(string email, string password) =>
        (await Auth.LoginAsync(email, password))?.Tokens;

    public void Dispose() => Db.Dispose();
}
