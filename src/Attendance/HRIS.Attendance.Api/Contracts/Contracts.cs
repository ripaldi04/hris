using System.ComponentModel.DataAnnotations;
using HRIS.Attendance.Api.Domain;

namespace HRIS.Attendance.Api.Contracts;

public record AttendanceResponse(
    Guid Id,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string DepartmentName,
    DateOnly WorkDate,
    DateTime CheckInAt,
    DateTime? CheckOutAt,
    bool IsLate,
    int LateMinutes,
    double? WorkedHours);

/// <summary>Keadaan absensi hari ini untuk user yang login.</summary>
public record TodayResponse(
    DateOnly WorkDate,
    bool IsWorkingDay,
    AttendanceResponse? Record,
    LeaveResponse? OnLeave,
    TimeOnly WorkStart,
    TimeOnly WorkEnd);

public record LeaveCreateRequest(
    [Required] LeaveType Type,
    DateOnly StartDate,
    DateOnly EndDate,
    [Required, MaxLength(500)] string Reason);

public record LeaveReviewRequest([MaxLength(500)] string? Note);

public record LeaveResponse(
    Guid Id,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string DepartmentName,
    string Type,
    DateOnly StartDate,
    DateOnly EndDate,
    int WorkingDays,
    string Reason,
    string Status,
    string? ReviewedByName,
    DateTime? ReviewedAt,
    string? ReviewNote,
    DateTime CreatedAt);

/// <summary>Rekap sebulan per karyawan, dipakai Payroll service.</summary>
public record AttendanceSummaryResponse(Guid EmployeeId, int PresentDays, int LateMinutes, int UnpaidLeaveDays);

public record LeaveBalanceResponse(int Year, int AnnualQuota, int Used, int Pending, int Remaining);

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}
