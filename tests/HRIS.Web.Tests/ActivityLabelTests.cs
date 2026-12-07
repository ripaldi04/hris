using HRIS.Web.Infrastructure;

namespace HRIS.Web.Tests;

public class ActivityLabelTests
{
    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36", "Chrome di Windows")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 Edg/131.0", "Edge di Windows")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1", "Safari di iOS")]
    [InlineData("Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36", "Chrome di Android")]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0", "Firefox di Linux")]
    [InlineData(null, "Tidak diketahui")]
    public void Perangkat_diringkas_dari_user_agent(string? ua, string expected) =>
        Assert.Equal(expected, UserAgents.Describe(ua));

    [Theory]
    [InlineData(true, false, null, "Berhasil")]
    [InlineData(true, true, null, "Berhasil (dengan MFA)")]
    [InlineData(false, false, "wrong-password", "Password salah")]
    [InlineData(false, false, "unknown-account", "Email tidak terdaftar")]
    [InlineData(false, true, "mfa-locked", "MFA terkunci")]
    public void Hasil_login_diberi_label(bool ok, bool mfa, string? reason, string expected)
    {
        var attempt = new LoginAttemptDto(Guid.NewGuid(), null, "a@b.c", null, ok, reason, mfa, null, null, DateTime.UtcNow);
        Assert.Equal(expected, attempt.ResultLabel);
    }

    [Fact]
    public void Kode_aksi_yang_belum_dikenal_tetap_ditampilkan_apa_adanya() =>
        Assert.Equal("contoh.baru", AuditLabels.Action("contoh.baru"));
}
