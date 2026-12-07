using System.ComponentModel.DataAnnotations;
using HRIS.Web.Infrastructure;

namespace HRIS.Web.Models;

public class SalaryFormViewModel
{
    [Required(ErrorMessage = "Gaji pokok wajib diisi.")]
    [Range(1, 1_000_000_000, ErrorMessage = "Gaji pokok antara 1 dan 1.000.000.000.")]
    [Display(Name = "Gaji pokok")]
    public decimal? BaseSalary { get; set; }

    [Range(0, 1_000_000_000, ErrorMessage = "Tunjangan tetap antara 0 dan 1.000.000.000.")]
    [Display(Name = "Tunjangan tetap")]
    public decimal FixedAllowance { get; set; }

    [Range(0, 10_000_000, ErrorMessage = "Uang makan antara 0 dan 10.000.000 per hari.")]
    [Display(Name = "Uang makan per hari hadir")]
    public decimal MealAllowancePerDay { get; set; }

    public static SalaryFormViewModel From(SalaryDto? s) => s is null
        ? new()
        : new() { BaseSalary = Whole(s.BaseSalary), FixedAllowance = Whole(s.FixedAllowance), MealAllowancePerDay = Whole(s.MealAllowancePerDay) };

    // API mengirim 2 desimal (8000000.00); input number cukup rupiah penuh.
    private static decimal Whole(decimal value) => decimal.Round(value, 0);

    public object ToRequest() => new { BaseSalary = BaseSalary!.Value, FixedAllowance, MealAllowancePerDay };
}

public class EmployeeDetailsViewModel
{
    public EmployeeDto Employee { get; set; } = null!;
    public SalaryDto? Salary { get; set; }
    public SalaryFormViewModel SalaryForm { get; set; } = new();

    /// <summary>Akun login karyawan, bila sudah terhubung.</summary>
    public UserDto? Account { get; set; }

    /// <summary>Perubahan terakhir yang terkait karyawan ini. Null bila log aktivitas sedang tidak bisa dimuat.</summary>
    public List<AuditLogDto>? History { get; set; }
}

public class PayrollIndexViewModel
{
    public List<PayrollRunDto> Runs { get; set; } = [];
    public int Year { get; set; }
    public int Month { get; set; }
}
