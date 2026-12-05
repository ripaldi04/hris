using System.ComponentModel.DataAnnotations;

namespace HRIS.Payroll.Api.Contracts;

public record SalaryRequest(
    [Range(1, 1_000_000_000)] decimal BaseSalary,
    [Range(0, 1_000_000_000)] decimal FixedAllowance,
    [Range(0, 10_000_000)] decimal MealAllowancePerDay);

public record SalaryResponse(
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    decimal BaseSalary,
    decimal FixedAllowance,
    decimal MealAllowancePerDay,
    DateTime UpdatedAt,
    string UpdatedByName);

public record CreateRunRequest([Range(2000, 2100)] int Year, [Range(1, 12)] int Month);

public record RunResponse(
    Guid Id,
    int Year,
    int Month,
    string Status,
    int WorkingDays,
    int EmployeeCount,
    decimal TotalGross,
    decimal TotalDeductions,
    decimal TotalNet,
    DateTime CreatedAt,
    string CreatedByName,
    DateTime? FinalizedAt,
    string? FinalizedByName);

/// <param name="Skipped">Karyawan aktif yang tidak digaji karena data gajinya belum diisi (hanya saat menghitung).</param>
public record RunDetailResponse(RunResponse Run, IReadOnlyList<PayslipResponse> Payslips, IReadOnlyList<string> Skipped);

public record PayslipResponse(
    Guid Id,
    Guid RunId,
    int Year,
    int Month,
    string Status,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string DepartmentName,
    string PositionName,
    int WorkingDays,
    int PresentDays,
    int LateMinutes,
    int UnpaidLeaveDays,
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
