using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Identity.Tests;

public class AuthServiceTests
{
    [Fact]
    public async Task Login_berhasil_dengan_password_benar()
    {
        using var ctx = new TestContext();
        await ctx.AddUserAsync();

        var result = await ctx.Auth.LoginAsync("  BUDI@hris.test ", TestContext.Password);

        Assert.NotNull(result);
        Assert.False(string.IsNullOrEmpty(result.AccessToken));
        Assert.Equal(1, await ctx.Db.RefreshTokens.CountAsync());
    }

    [Theory]
    [InlineData("budi@hris.test", "salah-password")]
    [InlineData("tidak-ada@hris.test", TestContext.Password)]
    public async Task Login_gagal_bila_email_atau_password_salah(string email, string password)
    {
        using var ctx = new TestContext();
        await ctx.AddUserAsync();

        Assert.Null(await ctx.Auth.LoginAsync(email, password));
    }

    [Fact]
    public async Task Login_gagal_bila_user_nonaktif()
    {
        using var ctx = new TestContext();
        await ctx.AddUserAsync(active: false);

        Assert.Null(await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password));
    }

    [Fact]
    public async Task Refresh_memberi_token_baru_dan_mencabut_yang_lama()
    {
        using var ctx = new TestContext();
        await ctx.AddUserAsync();
        var first = (await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password))!;

        var second = await ctx.Auth.RefreshAsync(first.RefreshToken);

        Assert.NotNull(second);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Null(await ctx.Auth.RefreshAsync(first.RefreshToken)); // token lama sudah tidak berlaku
    }

    [Fact]
    public async Task Memakai_ulang_refresh_token_lama_mencabut_semua_sesi()
    {
        using var ctx = new TestContext();
        await ctx.AddUserAsync();
        var first = (await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password))!;
        var second = (await ctx.Auth.RefreshAsync(first.RefreshToken))!;

        await ctx.Auth.RefreshAsync(first.RefreshToken); // dipakai ulang: tanda token dicuri

        Assert.Null(await ctx.Auth.RefreshAsync(second.RefreshToken));
        Assert.False(await ctx.Db.RefreshTokens.AnyAsync(t => t.RevokedAt == null));
    }

    [Fact]
    public async Task Refresh_gagal_setelah_kedaluwarsa()
    {
        using var ctx = new TestContext();
        await ctx.AddUserAsync();
        var tokens = (await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password))!;

        ctx.Clock.Advance(TimeSpan.FromDays(8));

        Assert.Null(await ctx.Auth.RefreshAsync(tokens.RefreshToken));
    }

    [Fact]
    public async Task Logout_mencabut_refresh_token()
    {
        using var ctx = new TestContext();
        await ctx.AddUserAsync();
        var tokens = (await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password))!;

        await ctx.Auth.LogoutAsync(tokens.RefreshToken);

        Assert.Null(await ctx.Auth.RefreshAsync(tokens.RefreshToken));
    }
}

public class UserServiceTests
{
    [Fact]
    public async Task Create_memberi_role_Employee_secara_default()
    {
        using var ctx = new TestContext();

        var (user, error) = await ctx.Users.CreateAsync(new CreateUserRequest("Sari@HRIS.test", "Sari", "Rahasia_123", null));

        Assert.Null(error);
        Assert.Equal("sari@hris.test", user!.Email);
        Assert.Equal([Roles.Employee], user.Roles);
    }

    [Fact]
    public async Task Create_menolak_email_ganda_dan_role_tidak_dikenal()
    {
        using var ctx = new TestContext();
        await ctx.AddUserAsync();

        var (_, duplicate) = await ctx.Users.CreateAsync(new CreateUserRequest("budi@hris.test", "Budi", "Rahasia_123", null));
        var (_, badRole) = await ctx.Users.CreateAsync(new CreateUserRequest("baru@hris.test", "Baru", "Rahasia_123", ["Manager"]));

        Assert.NotNull(duplicate);
        Assert.Contains("Manager", badRole);
    }

    [Fact]
    public async Task SetRoles_mengganti_role_dan_mencabut_sesi()
    {
        using var ctx = new TestContext();
        var budi = await ctx.AddUserAsync();
        var tokens = (await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password))!;

        var (user, error) = await ctx.Users.SetRolesAsync(budi.Id, [Roles.HR]);

        Assert.Null(error);
        Assert.Equal([Roles.HR], user!.Roles);
        Assert.Null(await ctx.Auth.RefreshAsync(tokens.RefreshToken));
    }

    [Fact]
    public async Task Nonaktifkan_user_mencabut_sesi()
    {
        using var ctx = new TestContext();
        var budi = await ctx.AddUserAsync();
        var tokens = (await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password))!;

        await ctx.Users.SetActiveAsync(budi.Id, false);

        Assert.Null(await ctx.Auth.RefreshAsync(tokens.RefreshToken));
        Assert.Null(await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password));
    }
}
