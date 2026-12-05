using System.ComponentModel.DataAnnotations;

namespace HRIS.Payroll.Api.Services;

/// <summary>
/// Tarif potongan. Nilainya disederhanakan untuk portofolio, sesuaikan dengan aturan yang berlaku.
/// </summary>
public class PayrollOptions
{
    public const string Section = "Payroll";

    [Required] public string TimeZone { get; set; } = "Asia/Jakarta";

    /// <summary>Potongan per menit terlambat.</summary>
    [Range(0, 1_000_000)] public decimal LatePenaltyPerMinute { get; set; } = 1_000m;

    /// <summary>BPJS Kesehatan bagian karyawan, dengan batas upah.</summary>
    [Range(0, 1)] public decimal BpjsKesehatanRate { get; set; } = 0.01m;
    public decimal BpjsKesehatanWageCap { get; set; } = 12_000_000m;

    /// <summary>BPJS Ketenagakerjaan Jaminan Hari Tua bagian karyawan.</summary>
    [Range(0, 1)] public decimal JhtRate { get; set; } = 0.02m;

    /// <summary>BPJS Ketenagakerjaan Jaminan Pensiun bagian karyawan, dengan batas upah.</summary>
    [Range(0, 1)] public decimal JpRate { get; set; } = 0.01m;
    public decimal JpWageCap { get; set; } = 10_547_400m;

    /// <summary>PTKP setahun. Semua karyawan dianggap TK/0.</summary>
    public decimal AnnualPtkp { get; set; } = 54_000_000m;
    [Range(0, 1)] public decimal BiayaJabatanRate { get; set; } = 0.05m;
    public decimal BiayaJabatanMonthlyCap { get; set; } = 500_000m;
}

public record PayInput(
    decimal BaseSalary,
    decimal FixedAllowance,
    decimal MealAllowancePerDay,
    int WorkingDays,
    int PresentDays,
    int LateMinutes,
    int UnpaidLeaveDays);

public record PayBreakdown(
    decimal BaseSalary,
    decimal FixedAllowance,
    decimal MealAllowance,
    decimal GrossPay,
    decimal UnpaidLeaveDeduction,
    decimal LateDeduction,
    decimal BpjsKesehatan,
    decimal BpjsJht,
    decimal BpjsJp,
    decimal IncomeTax,
    decimal TotalDeductions,
    decimal NetPay);

/// <summary>
/// Perhitungan gaji bulanan. Fungsi murni tanpa database, supaya mudah diuji.
/// <list type="bullet">
/// <item>Pendapatan: gaji pokok + tunjangan tetap + uang makan (hari hadir x tarif).</item>
/// <item>Cuti di luar tanggungan memotong (gaji pokok + tunjangan tetap) / hari kerja per hari.</item>
/// <item>BPJS dihitung dari gaji pokok + tunjangan tetap.</item>
/// <item>PPh 21 metode setahun disederhanakan: (bruto - biaya jabatan - JHT - JP) x 12 - PTKP, tarif progresif Pasal 17.</item>
/// </list>
/// Semua angka dibulatkan ke rupiah penuh.
/// </summary>
public class PayrollCalculator(PayrollOptions options)
{
    private static readonly (decimal UpTo, decimal Rate)[] TaxBrackets =
    [
        (60_000_000m, 0.05m),
        (250_000_000m, 0.15m),
        (500_000_000m, 0.25m),
        (5_000_000_000m, 0.30m),
        (decimal.MaxValue, 0.35m),
    ];

    public PayBreakdown Calculate(PayInput input)
    {
        var o = options;
        var workingDays = Math.Max(0, input.WorkingDays);
        var present = Math.Clamp(input.PresentDays, 0, workingDays);
        var unpaidDays = Math.Clamp(input.UnpaidLeaveDays, 0, workingDays);

        var fixedPay = input.BaseSalary + input.FixedAllowance;
        var meal = Round(present * input.MealAllowancePerDay);
        var gross = fixedPay + meal;

        var unpaid = workingDays == 0 ? 0 : Round(fixedPay / workingDays * unpaidDays);
        var late = Round(Math.Max(0, input.LateMinutes) * o.LatePenaltyPerMinute);

        var kesehatan = Round(Math.Min(fixedPay, o.BpjsKesehatanWageCap) * o.BpjsKesehatanRate);
        var jht = Round(fixedPay * o.JhtRate);
        var jp = Round(Math.Min(fixedPay, o.JpWageCap) * o.JpRate);

        var earned = Math.Max(0, gross - unpaid - late);
        var tax = MonthlyIncomeTax(earned, jht, jp);

        var deductions = unpaid + late + kesehatan + jht + jp + tax;
        return new PayBreakdown(
            input.BaseSalary, input.FixedAllowance, meal, gross,
            unpaid, late, kesehatan, jht, jp, tax, deductions,
            Math.Max(0, gross - deductions));
    }

    public decimal MonthlyIncomeTax(decimal monthlyGross, decimal jht, decimal jp)
    {
        var biayaJabatan = Math.Min(monthlyGross * options.BiayaJabatanRate, options.BiayaJabatanMonthlyCap);
        var annualNet = (monthlyGross - biayaJabatan - jht - jp) * 12;
        // PKP dibulatkan ke bawah ke ribuan penuh.
        var pkp = Math.Floor((annualNet - options.AnnualPtkp) / 1000m) * 1000m;
        return pkp <= 0 ? 0 : Round(AnnualTax(pkp) / 12);
    }

    /// <summary>Pajak setahun dengan tarif progresif.</summary>
    public static decimal AnnualTax(decimal pkp)
    {
        decimal tax = 0, lower = 0;
        foreach (var (upTo, rate) in TaxBrackets)
        {
            if (pkp <= lower) break;
            tax += (Math.Min(pkp, upTo) - lower) * rate;
            lower = upTo;
        }
        return tax;
    }

    public static decimal Round(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);

    public static int WorkingDaysInMonth(int year, int month)
    {
        var days = 0;
        for (var d = 1; d <= DateTime.DaysInMonth(year, month); d++)
            if (new DateOnly(year, month, d).DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                days++;
        return days;
    }
}
