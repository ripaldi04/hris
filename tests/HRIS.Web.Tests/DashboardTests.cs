using HRIS.Web.Infrastructure;
using HRIS.Web.Models;

namespace HRIS.Web.Tests;

public class DashboardTests
{
    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(3, 3, 1)]     // data kecil: jarak minimal 1, tidak ada label pecahan
    [InlineData(7, 8, 2)]
    [InlineData(37, 40, 10)]
    [InlineData(120, 150, 50)]
    public void Sumbu_jumlah_orang_memakai_angka_bulat(decimal max, decimal top, decimal step)
    {
        var ticks = ChartFormat.NiceTicks(max, integer: true);
        Assert.Equal((top, step), ticks);
        Assert.True(ticks.Top >= max);
    }

    [Fact]
    public void Sumbu_rupiah_mencakup_nilai_terbesar()
    {
        var (top, step) = ChartFormat.NiceTicks(48_750_000m, integer: false);
        Assert.Equal(60_000_000m, top);
        Assert.Equal(20_000_000m, step);
    }

    [Theory]
    [InlineData(950, "Rp 950")]
    [InlineData(12_500, "Rp 12,5 rb")]
    [InlineData(12_500_000, "Rp 12,5 jt")]
    [InlineData(1_250_000_000, "Rp 1,3 M")]
    public void Rupiah_ringkas_untuk_sumbu(decimal value, string expected) =>
        Assert.Equal(expected, ChartFormat.RupiahShort(value));

    [Fact]
    public void Hari_kerja_terakhir_melewati_akhir_pekan()
    {
        // Senin 7 Desember 2026: 5 hari kerja terakhir = Selasa 1 s.d. Senin 7 (Sabtu-Minggu dilewati).
        var days = DashboardService.RecentWorkdays(new DateOnly(2026, 12, 7), 5);

        Assert.Equal(
            [new(2026, 12, 1), new(2026, 12, 2), new(2026, 12, 3), new(2026, 12, 4), new DateOnly(2026, 12, 7)],
            days);
    }
}
