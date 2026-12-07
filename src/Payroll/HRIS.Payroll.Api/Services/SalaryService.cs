using HRIS.BuildingBlocks.Audit;
using HRIS.Payroll.Api.Contracts;
using HRIS.Payroll.Api.Data;
using HRIS.Payroll.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Payroll.Api.Services;

public class SalaryService(AppDbContext db, IEmployeeClient employees, TimeProvider clock, ILogger<SalaryService> logger, IAuditContext? auditContext = null)
{
    private static SalaryResponse ToResponse(SalaryProfile s) => new(
        s.EmployeeId, s.EmployeeNumber, s.EmployeeName,
        s.BaseSalary, s.FixedAllowance, s.MealAllowancePerDay, s.UpdatedAt, s.UpdatedByName);

    public async Task<SalaryResponse?> GetAsync(Guid employeeId, CancellationToken ct = default)
    {
        var s = await db.Salaries.AsNoTracking().SingleOrDefaultAsync(x => x.EmployeeId == employeeId, ct);
        return s is null ? null : ToResponse(s);
    }

    public async Task<List<SalaryResponse>> ListAsync(CancellationToken ct = default) =>
        (await db.Salaries.AsNoTracking().OrderBy(x => x.EmployeeNumber).ToListAsync(ct))
        .Select(ToResponse).ToList();

    public async Task<Result<SalaryResponse>> UpsertAsync(Guid employeeId, SalaryRequest req, string updatedBy, CancellationToken ct = default)
    {
        EmployeeInfo? employee;
        try
        {
            employee = await employees.GetAsync(employeeId, ct);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Employee API tidak bisa dihubungi");
            return Result<SalaryResponse>.Unavailable("Employee service tidak bisa dihubungi.");
        }
        if (employee is null) return Result<SalaryResponse>.NotFound("Karyawan tidak ditemukan.");

        var s = await db.Salaries.SingleOrDefaultAsync(x => x.EmployeeId == employeeId, ct);
        var isNew = s is null;
        var changes = new AuditChanges()
            .Money("Gaji pokok", s?.BaseSalary, PayrollCalculator.Round(req.BaseSalary))
            .Money("Tunjangan tetap", s?.FixedAllowance, PayrollCalculator.Round(req.FixedAllowance))
            .Money("Uang makan per hari", s?.MealAllowancePerDay, PayrollCalculator.Round(req.MealAllowancePerDay));
        if (s is null)
        {
            s = new SalaryProfile { EmployeeId = employeeId };
            db.Salaries.Add(s);
        }
        s.EmployeeNumber = employee.EmployeeNumber;
        s.EmployeeName = employee.FullName;
        s.BaseSalary = PayrollCalculator.Round(req.BaseSalary);
        s.FixedAllowance = PayrollCalculator.Round(req.FixedAllowance);
        s.MealAllowancePerDay = PayrollCalculator.Round(req.MealAllowancePerDay);
        s.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        s.UpdatedByName = updatedBy;
        if (changes.Any)
        {
            var actor = auditContext?.Actor ?? new AuditActor(null, updatedBy);
            db.AddAudit("payroll", AuditActions.SalaryUpdated, actor, "Salary", employeeId.ToString(), employee.FullName,
                isNew ? $"Mengisi data gaji {employee.FullName}" : $"Mengubah data gaji {employee.FullName}",
                s.UpdatedAt, changes, employeeId);
        }
        await db.SaveChangesAsync(ct);
        return Result<SalaryResponse>.Ok(ToResponse(s));
    }
}
