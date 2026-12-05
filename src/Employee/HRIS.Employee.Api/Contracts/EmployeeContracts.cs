using System.ComponentModel.DataAnnotations;
using HRIS.Employee.Api.Domain;

namespace HRIS.Employee.Api.Contracts;

// ---- Departemen ----
public record DepartmentRequest(
    [Required, MaxLength(20)] string Code,
    [Required, MaxLength(100)] string Name,
    bool IsActive = true);

public record DepartmentResponse(int Id, string Code, string Name, bool IsActive, int EmployeeCount);

// ---- Jabatan ----
public record PositionRequest(
    [Required, MaxLength(20)] string Code,
    [Required, MaxLength(100)] string Name,
    [Range(1, int.MaxValue)] int DepartmentId,
    bool IsActive = true);

public record PositionResponse(int Id, string Code, string Name, bool IsActive, int DepartmentId, string DepartmentName);

// ---- Karyawan ----
public record EmployeeRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(256)] string Email,
    [MaxLength(30)] string? Phone,
    DateOnly HireDate,
    [Range(1, int.MaxValue)] int DepartmentId,
    [Range(1, int.MaxValue)] int PositionId,
    Guid? UserId);

public record SetStatusRequest([Required] EmploymentStatus Status);

public record EmployeeResponse(
    Guid Id,
    string EmployeeNumber,
    string FullName,
    string Email,
    string? Phone,
    DateOnly HireDate,
    string Status,
    int DepartmentId,
    string DepartmentName,
    int PositionId,
    string PositionName,
    Guid? UserId);

public record EmployeeQuery(
    string? Search,
    int? DepartmentId,
    EmploymentStatus? Status,
    int Page = 1,
    int PageSize = 20);

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}
