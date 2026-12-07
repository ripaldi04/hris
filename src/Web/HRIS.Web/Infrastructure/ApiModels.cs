using System.Net;

namespace HRIS.Web.Infrastructure;

// Bentuk data yang dikirim/diterima dari API. Nama properti mengikuti JSON camelCase dari service.

public record TokenResponse(string AccessToken, DateTime AccessTokenExpiresAt, string RefreshToken, DateTime RefreshTokenExpiresAt);

/// <summary>Jawaban POST /auth/login: token (200) atau tantangan MFA (202).</summary>
public record LoginReply(
    string? AccessToken, DateTime AccessTokenExpiresAt, string? RefreshToken, DateTime RefreshTokenExpiresAt,
    bool MfaRequired, string? MfaToken, DateTime? MfaTokenExpiresAt)
{
    public TokenResponse ToTokens() => new(AccessToken!, AccessTokenExpiresAt, RefreshToken!, RefreshTokenExpiresAt);
}

public record MfaStatusDto(bool Enabled, int RecoveryCodesLeft);

public record MfaSetupDto(string Secret, string OtpAuthUri);

public record MfaCodesDto(string[] RecoveryCodes);

/// <param name="ActivatedAt">Kapan user membuat password sendiri. Null = undangan belum diterima.</param>
public record UserDto(Guid Id, string Email, string FullName, bool IsActive, string[] Roles, DateTime CreatedAt, DateTime? ActivatedAt = null)
{
    public bool PendingActivation => ActivatedAt is null;
}

/// <param name="Outcome">Invited, Resent, atau AlreadyActive.</param>
public record InviteResultDto(UserDto User, string Outcome);

/// <param name="Purpose">Invitation atau PasswordReset.</param>
public record TokenInfoDto(string Email, string FullName, string Purpose, DateTime ExpiresAt)
{
    public bool IsInvitation => Purpose == "Invitation";
}

public record DepartmentDto(int Id, string Code, string Name, bool IsActive, int EmployeeCount);

public record PositionDto(int Id, string Code, string Name, bool IsActive, int DepartmentId, string DepartmentName);

public record EmployeeDto(
    Guid Id, string EmployeeNumber, string FullName, string Email, string? Phone, DateOnly HireDate, string Status,
    int DepartmentId, string DepartmentName, int PositionId, string PositionName, Guid? UserId);

public record AttendanceDto(
    Guid Id, Guid EmployeeId, string EmployeeNumber, string EmployeeName, string DepartmentName, DateOnly WorkDate,
    DateTime CheckInAt, DateTime? CheckOutAt, bool IsLate, int LateMinutes, double? WorkedHours);

public record TodayDto(DateOnly WorkDate, bool IsWorkingDay, AttendanceDto? Record, LeaveDto? OnLeave, TimeOnly WorkStart, TimeOnly WorkEnd);

public record LeaveDto(
    Guid Id, Guid EmployeeId, string EmployeeNumber, string EmployeeName, string DepartmentName, string Type,
    DateOnly StartDate, DateOnly EndDate, int WorkingDays, string Reason, string Status,
    string? ReviewedByName, DateTime? ReviewedAt, string? ReviewNote, DateTime CreatedAt);

public record LeaveBalanceDto(int Year, int AnnualQuota, int Used, int Pending, int Remaining);

public static class LeaveLabels
{
    public static readonly string[] Types = ["Annual", "Sick", "Unpaid"];
    public static readonly string[] Statuses = ["Pending", "Approved", "Rejected", "Cancelled"];

    public static string Type(string t) => t switch
    {
        "Annual" => "Cuti tahunan",
        "Sick" => "Sakit",
        "Unpaid" => "Cuti di luar tanggungan",
        _ => t,
    };

    public static string Status(string s) => s switch
    {
        "Pending" => "Menunggu",
        "Approved" => "Disetujui",
        "Rejected" => "Ditolak",
        "Cancelled" => "Dibatalkan",
        _ => s,
    };

    public static string Badge(string s) => s switch
    {
        "Pending" => "text-bg-warning",
        "Approved" => "text-bg-success",
        "Rejected" => "text-bg-danger",
        _ => "text-bg-secondary",
    };
}

public record SalaryDto(
    Guid EmployeeId, string EmployeeNumber, string EmployeeName,
    decimal BaseSalary, decimal FixedAllowance, decimal MealAllowancePerDay,
    DateTime UpdatedAt, string UpdatedByName);

public record PayrollRunDto(
    Guid Id, int Year, int Month, string Status, int WorkingDays, int EmployeeCount,
    decimal TotalGross, decimal TotalDeductions, decimal TotalNet,
    DateTime CreatedAt, string CreatedByName, DateTime? FinalizedAt, string? FinalizedByName);

public record PayrollRunDetailDto(PayrollRunDto Run, List<PayslipDto> Payslips, List<string> Skipped);

public record PayslipDto(
    Guid Id, Guid RunId, int Year, int Month, string Status,
    Guid EmployeeId, string EmployeeNumber, string EmployeeName, string DepartmentName, string PositionName,
    int WorkingDays, int PresentDays, int LateMinutes, int UnpaidLeaveDays,
    decimal BaseSalary, decimal FixedAllowance, decimal MealAllowance, decimal GrossPay,
    decimal UnpaidLeaveDeduction, decimal LateDeduction, decimal BpjsKesehatan, decimal BpjsJht, decimal BpjsJp,
    decimal IncomeTax, decimal TotalDeductions, decimal NetPay);

public static class PayrollLabels
{
    public static string Status(string s) => s switch
    {
        "Draft" => "Draf",
        "Finalized" => "Final",
        _ => s,
    };

    public static string Badge(string s) => s == "Finalized" ? "text-bg-success" : "text-bg-warning";
}

public record PagedResult<T>(List<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);

public static class EmploymentStatuses
{
    public static readonly string[] All = ["Active", "OnLeave", "Resigned", "Terminated"];

    /// <summary>Masih bekerja (aktif atau cuti panjang): boleh punya akun login yang aktif.</summary>
    public static bool IsWorking(string status) => status is "Active" or "OnLeave";

    public static string Label(string status) => status switch
    {
        "Active" => "Aktif",
        "OnLeave" => "Cuti panjang",
        "Resigned" => "Mengundurkan diri",
        "Terminated" => "Diberhentikan",
        _ => status,
    };

    public static string Badge(string status) => status switch
    {
        "Active" => "text-bg-success",
        "OnLeave" => "text-bg-warning",
        _ => "text-bg-secondary",
    };
}

/// <summary>Hasil panggilan API: data bila sukses, atau status dan pesan error dari ProblemDetails.</summary>
public record ApiResult<T>(HttpStatusCode Status, T? Value, string? Error)
{
    public bool Ok => (int)Status is >= 200 and < 300;
    public bool NotFound => Status == HttpStatusCode.NotFound;
}

/// <summary>Sesi login habis (refresh token ditolak). Ditangani dengan logout dan arahkan ke halaman login.</summary>
public class SessionExpiredException() : Exception("Sesi login sudah habis.");

/// <summary>API menolak akses (403).</summary>
public class ApiForbiddenException() : Exception("Akses ditolak oleh API.");
