namespace HRIS.Payroll.Api.Domain;

/// <summary>Komponen gaji tetap seorang karyawan. Diisi Admin/HR.</summary>
public class SalaryProfile
{
    /// <summary>Id karyawan di Employee service.</summary>
    public Guid EmployeeId { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;

    public decimal BaseSalary { get; set; }
    public decimal FixedAllowance { get; set; }
    public decimal MealAllowancePerDay { get; set; }

    public DateTime UpdatedAt { get; set; }
    public string UpdatedByName { get; set; } = string.Empty;
}

public enum RunStatus
{
    /// <summary>Masih bisa dihitung ulang; belum terlihat oleh karyawan.</summary>
    Draft = 1,

    /// <summary>Terkunci; slip gaji terlihat oleh karyawan dan email dikirim.</summary>
    Finalized = 2,
}

/// <summary>Penggajian satu periode (bulan).</summary>
public class PayrollRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Year { get; set; }
    public int Month { get; set; }
    public RunStatus Status { get; set; } = RunStatus.Draft;
    public int WorkingDays { get; set; }

    public int EmployeeCount { get; set; }
    public decimal TotalGross { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal TotalNet { get; set; }

    public DateTime CreatedAt { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime? FinalizedAt { get; set; }
    public string? FinalizedByName { get; set; }

    public List<Payslip> Payslips { get; set; } = [];
}

/// <summary>Slip gaji. Semua angka disalin saat dihitung, jadi tidak berubah bila data gaji berubah kemudian.</summary>
public class Payslip
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RunId { get; set; }
    public PayrollRun Run { get; set; } = null!;

    public Guid EmployeeId { get; set; }
    /// <summary>Akun login karyawan, untuk menampilkan "slip gaji saya".</summary>
    public Guid? UserId { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
    public string PositionName { get; set; } = string.Empty;

    public int WorkingDays { get; set; }
    public int PresentDays { get; set; }
    public int LateMinutes { get; set; }
    public int UnpaidLeaveDays { get; set; }

    public decimal BaseSalary { get; set; }
    public decimal FixedAllowance { get; set; }
    public decimal MealAllowance { get; set; }
    public decimal GrossPay { get; set; }

    public decimal UnpaidLeaveDeduction { get; set; }
    public decimal LateDeduction { get; set; }
    public decimal BpjsKesehatan { get; set; }
    public decimal BpjsJht { get; set; }
    public decimal BpjsJp { get; set; }
    public decimal IncomeTax { get; set; }
    public decimal TotalDeductions { get; set; }

    public decimal NetPay { get; set; }
}
