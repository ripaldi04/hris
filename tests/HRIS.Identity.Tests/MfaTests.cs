using System.Text;
using HRIS.Identity.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Identity.Tests;

public class TotpTests
{
    // Vektor uji RFC 6238 (SHA1, kunci "12345678901234567890"), diambil 6 digit terakhir.
    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1234567890, "005924")]
    [InlineData(2000000000, "279037")]
    public void Kode_sesuai_vektor_uji_rfc6238(long unixTime, string expected)
    {
        var key = Encoding.ASCII.GetBytes("12345678901234567890");
        Assert.Equal(expected, Totp.Compute(key, unixTime / 30));
    }

    [Fact]
    public void Base32_bolak_balik()
    {
        var data = Encoding.ASCII.GetBytes("12345678901234567890");
        var encoded = Totp.Base32Encode(data);
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", encoded);
        Assert.Equal(data, Totp.Base32Decode(encoded));
    }

    [Fact]
    public void Kode_diterima_dalam_toleransi_satu_periode_dan_tidak_bisa_dipakai_ulang()
    {
        var secret = Totp.GenerateSecret();
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var key = Totp.Base32Decode(secret);
        var previous = Totp.Compute(key, Totp.StepAt(now) - 1);
        var old = Totp.Compute(key, Totp.StepAt(now) - 3);

        var step = Totp.Verify(secret, previous, now, lastUsedStep: 0);
        Assert.Equal(Totp.StepAt(now) - 1, step);
        Assert.Null(Totp.Verify(secret, previous, now, lastUsedStep: step!.Value));
        Assert.Null(Totp.Verify(secret, old, now, lastUsedStep: 0));
        Assert.Null(Totp.Verify(secret, "12ab56", now, lastUsedStep: 0));
    }
}

public class MfaServiceTests
{
    private static string CodeNow(TestContext ctx, string secret, int offsetSteps = 0) =>
        Totp.Compute(Totp.Base32Decode(secret), Totp.StepAt(ctx.Clock.Now) + offsetSteps);

    /// <summary>Mengaktifkan MFA untuk user baru. Mengembalikan rahasia dan kode cadangan.</summary>
    private static async Task<(Guid UserId, string Secret, string[] Recovery)> EnableAsync(TestContext ctx)
    {
        var user = await ctx.AddUserAsync();
        var setup = await ctx.Mfa.SetupAsync(user.Id);
        var enabled = await ctx.Mfa.EnableAsync(user.Id, CodeNow(ctx, setup.Value!.Secret));
        Assert.True(enabled.Ok, enabled.Error);
        ctx.Clock.Advance(TimeSpan.FromSeconds(30)); // kode berikutnya
        return (user.Id, setup.Value.Secret, enabled.Value!.RecoveryCodes);
    }

    [Fact]
    public async Task Setup_menghasilkan_qr_dan_rahasia_tersimpan_terenkripsi()
    {
        using var ctx = new TestContext();
        var user = await ctx.AddUserAsync();

        var setup = await ctx.Mfa.SetupAsync(user.Id);

        Assert.True(setup.Ok);
        Assert.StartsWith("otpauth://totp/HRIS:budi%40hris.test?secret=", setup.Value!.OtpAuthUri);
        var stored = await ctx.Db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        Assert.NotNull(stored.MfaPendingSecret);
        Assert.DoesNotContain(setup.Value.Secret, stored.MfaPendingSecret);
        Assert.False(stored.MfaEnabled);
    }

    [Fact]
    public async Task Aktivasi_dengan_kode_salah_ditolak()
    {
        using var ctx = new TestContext();
        var user = await ctx.AddUserAsync();
        await ctx.Mfa.SetupAsync(user.Id);

        var r = await ctx.Mfa.EnableAsync(user.Id, "000000");

        Assert.Equal(400, r.Status);
        Assert.False((await ctx.Mfa.StatusAsync(user.Id))!.Enabled);
    }

    [Fact]
    public async Task Login_dengan_mfa_butuh_kode_dan_kode_tidak_bisa_dipakai_dua_kali()
    {
        using var ctx = new TestContext();
        var (_, secret, recovery) = await EnableAsync(ctx);
        Assert.Equal(MfaService.RecoveryCodeCount, recovery.Length);

        var login = await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password);
        Assert.True(login!.MfaRequired);
        Assert.Null(login.Tokens);

        var code = CodeNow(ctx, secret);
        var ok = await ctx.Mfa.VerifyLoginAsync(login.MfaToken!, code);
        Assert.True(ok.Ok, ok.Error);
        Assert.False(string.IsNullOrEmpty(ok.Value!.AccessToken));

        var replay = await ctx.Mfa.VerifyLoginAsync(login.MfaToken!, code);
        Assert.Equal(400, replay.Status);
    }

    [Fact]
    public async Task Token_mfa_kedaluwarsa_setelah_5_menit()
    {
        using var ctx = new TestContext();
        var (_, secret, _) = await EnableAsync(ctx);
        var login = await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password);

        ctx.Clock.Advance(TimeSpan.FromMinutes(6));
        var r = await ctx.Mfa.VerifyLoginAsync(login!.MfaToken!, CodeNow(ctx, secret));

        Assert.Equal(401, r.Status);
    }

    [Fact]
    public async Task Access_token_tidak_bisa_dipakai_sebagai_token_mfa()
    {
        using var ctx = new TestContext();
        var (_, secret, _) = await EnableAsync(ctx);
        var user = await ctx.Db.Users.SingleAsync();
        var (access, _) = ctx.Tokens.CreateAccessToken(user, ["Employee"]);

        var r = await ctx.Mfa.VerifyLoginAsync(access, CodeNow(ctx, secret));

        Assert.Equal(401, r.Status);
    }

    [Fact]
    public async Task Kode_cadangan_hanya_berlaku_sekali()
    {
        using var ctx = new TestContext();
        var (userId, _, recovery) = await EnableAsync(ctx);
        var login = await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password);

        var first = await ctx.Mfa.VerifyLoginAsync(login!.MfaToken!, recovery[0].ToLowerInvariant());
        var again = await ctx.Mfa.VerifyLoginAsync(login.MfaToken!, recovery[0]);

        Assert.True(first.Ok, first.Error);
        Assert.Equal(400, again.Status);
        Assert.Equal(MfaService.RecoveryCodeCount - 1, (await ctx.Mfa.StatusAsync(userId))!.RecoveryCodesLeft);
    }

    [Fact]
    public async Task Lima_kode_salah_mengunci_verifikasi()
    {
        using var ctx = new TestContext();
        var (_, secret, _) = await EnableAsync(ctx);
        var login = await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password);

        for (var i = 0; i < MfaService.MaxFailedAttempts - 1; i++)
            Assert.Equal(400, (await ctx.Mfa.VerifyLoginAsync(login!.MfaToken!, "000000")).Status);
        Assert.Equal(429, (await ctx.Mfa.VerifyLoginAsync(login!.MfaToken!, "000000")).Status);

        // Kode benar pun ditolak selama terkunci.
        Assert.Equal(429, (await ctx.Mfa.VerifyLoginAsync(login.MfaToken!, CodeNow(ctx, secret))).Status);

        ctx.Clock.Advance(TimeSpan.FromMinutes(MfaService.LockMinutes) + TimeSpan.FromSeconds(1));
        var relogin = await ctx.Auth.LoginAsync("budi@hris.test", TestContext.Password);
        Assert.True((await ctx.Mfa.VerifyLoginAsync(relogin!.MfaToken!, CodeNow(ctx, secret))).Ok);
    }

    [Fact]
    public async Task Menonaktifkan_mfa_butuh_password_dan_kode()
    {
        using var ctx = new TestContext();
        var (userId, secret, _) = await EnableAsync(ctx);

        Assert.Equal(400, (await ctx.Mfa.DisableAsync(userId, "salah", CodeNow(ctx, secret))).Status);
        Assert.True((await ctx.Mfa.DisableAsync(userId, TestContext.Password, CodeNow(ctx, secret))).Ok);

        Assert.False((await ctx.Mfa.StatusAsync(userId))!.Enabled);
        Assert.Empty(ctx.Db.RecoveryCodes);
        Assert.NotNull(await ctx.LoginAsync("budi@hris.test", TestContext.Password));
    }

    [Fact]
    public async Task Reset_oleh_admin_mematikan_mfa_dan_mencabut_sesi()
    {
        using var ctx = new TestContext();
        var user = await ctx.AddUserAsync();
        var tokens = (await ctx.LoginAsync("budi@hris.test", TestContext.Password))!;
        var setup = await ctx.Mfa.SetupAsync(user.Id);
        await ctx.Mfa.EnableAsync(user.Id, CodeNow(ctx, setup.Value!.Secret));

        Assert.True(await ctx.Mfa.ResetAsync(user.Id));

        Assert.False((await ctx.Mfa.StatusAsync(user.Id))!.Enabled);
        Assert.Null(await ctx.Auth.RefreshAsync(tokens.RefreshToken));
    }
}
