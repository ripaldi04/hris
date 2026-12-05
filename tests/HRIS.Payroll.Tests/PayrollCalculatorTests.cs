using HRIS.Payroll.Api.Services;

namespace HRIS.Payroll.Tests;

public class PayrollCalculatorTests
{
    private readonly PayrollCalculator _calc = new(new PayrollOptions());

    private static PayInput Input(decimal baseSalary, decimal allowance = 0, decimal meal = 0,
        int workingDays = 22, int present = 22, int late = 0, int unpaid = 0) =>
        new(baseSalary, allowance, meal, workingDays, present, late, unpaid);

    [Fact]
    public void Gaji_sederhana_dihitung_dengan_bpjs_dan_pph21()
    {
        var r = _calc.Calculate(Input(5_000_000));

        Assert.Equal(5_000_000, r.GrossPay);
        Assert.Equal(50_000, r.BpjsKesehatan);
        Assert.Equal(100_000, r.BpjsJht);
        Assert.Equal(50_000, r.BpjsJp);
        // (5.000.000 - 250.000 - 100.000 - 50.000) x 12 - 54.000.000 = 1.200.000; 5% / 12 = 5.000
        Assert.Equal(5_000, r.IncomeTax);
        Assert.Equal(4_795_000, r.NetPay);
    }

    [Fact]
    public void Uang_makan_cuti_tanpa_gaji_dan_terlambat_ikut_dihitung()
    {
        var r = _calc.Calculate(Input(8_000_000, 1_000_000, 50_000, workingDays: 22, present: 20, late: 30, unpaid: 1));

        Assert.Equal(1_000_000, r.MealAllowance);
        Assert.Equal(10_000_000, r.GrossPay);
        Assert.Equal(409_091, r.UnpaidLeaveDeduction); // 9.000.000 / 22
        Assert.Equal(30_000, r.LateDeduction);
        Assert.Equal(90_000, r.BpjsKesehatan);
        Assert.Equal(180_000, r.BpjsJht);
        Assert.Equal(90_000, r.BpjsJp);
        Assert.Equal(215_642, r.IncomeTax);
        Assert.Equal(1_014_733, r.TotalDeductions);
        Assert.Equal(8_985_267, r.NetPay);
    }

    [Fact]
    public void Bpjs_kesehatan_dan_jp_memakai_batas_upah()
    {
        var r = _calc.Calculate(Input(20_000_000));

        Assert.Equal(120_000, r.BpjsKesehatan); // 1% x 12.000.000
        Assert.Equal(400_000, r.BpjsJht);       // JHT tanpa batas
        Assert.Equal(105_474, r.BpjsJp);        // 1% x 10.547.400
    }

    [Fact]
    public void Penghasilan_di_bawah_ptkp_tidak_kena_pajak()
    {
        Assert.Equal(0, _calc.Calculate(Input(4_000_000)).IncomeTax);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(60_000_000, 3_000_000)]
    [InlineData(300_000_000, 44_000_000)] // 3jt + 28,5jt + 12,5jt
    public void Tarif_progresif_pasal_17(decimal pkp, decimal expected)
    {
        Assert.Equal(expected, PayrollCalculator.AnnualTax(pkp));
    }

    [Fact]
    public void Hari_hadir_tidak_melebihi_hari_kerja()
    {
        var r = _calc.Calculate(Input(5_000_000, meal: 10_000, workingDays: 22, present: 30));
        Assert.Equal(220_000, r.MealAllowance);
    }

    [Theory]
    [InlineData(2026, 6, 22)]
    [InlineData(2026, 2, 20)]
    [InlineData(2026, 12, 23)]
    public void Hari_kerja_dalam_sebulan(int year, int month, int expected)
    {
        Assert.Equal(expected, PayrollCalculator.WorkingDaysInMonth(year, month));
    }
}
