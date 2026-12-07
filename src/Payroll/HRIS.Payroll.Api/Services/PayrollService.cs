using System.Linq.Expressions;
using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks.Messaging;
using HRIS.Payroll.Api.Contracts;
using HRIS.Payroll.Api.Data;
using HRIS.Payroll.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HRIS.Payroll.Api.Services;

public class PayrollService(
    AppDbContext db,
    IEmployeeClient employees,
    IAttendanceClient attendance,
    PayrollCalculator calculator,
    IOptions<PayrollOptions> options,
    TimeProvider clock,
    ILogger<PayrollService> logger,
    IAuditContext? auditContext = null)
{
    private AuditActor ActorOr(string name) => auditContext?.Actor ?? new AuditActor(null, name);

    private static string PeriodLabel(int year, int month) =>
        new DateTime(year, month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("id-ID"));

    public static readonly Expression<Func<PayrollRun, RunResponse>> ToRunResponse = r => new RunResponse(
        r.Id, r.Year, r.Month, r.Status.ToString(), r.WorkingDays, r.EmployeeCount,
        r.TotalGross, r.TotalDeductions, r.TotalNet, r.CreatedAt, r.CreatedByName, r.FinalizedAt, r.FinalizedByName);

    private static readonly Func<PayrollRun, RunResponse> ToRunResponseFn = ToRunResponse.Compile();

    public static readonly Expression<Func<Payslip, PayslipResponse>> ToPayslipResponse = p => new PayslipResponse(
        p.Id, p.RunId, p.Run.Year, p.Run.Month, p.Run.Status.ToString(),
        p.EmployeeId, p.EmployeeNumber, p.EmployeeName, p.DepartmentName, p.PositionName,
        p.WorkingDays, p.PresentDays, p.LateMinutes, p.UnpaidLeaveDays,
        p.BaseSalary, p.FixedAllowance, p.MealAllowance, p.GrossPay,
        p.UnpaidLeaveDeduction, p.LateDeduction, p.BpjsKesehatan, p.BpjsJht, p.BpjsJp, p.IncomeTax,
        p.TotalDeductions, p.NetPay);

    private static readonly Func<Payslip, PayslipResponse> ToPayslipResponseFn = ToPayslipResponse.Compile();

    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    private DateOnly Today
    {
        get
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(UtcNow, zone));
        }
    }

    /// <summary>
    /// Menghitung gaji satu periode. Bila periode itu sudah punya draft, draft dihitung ulang.
    /// Periode yang sudah final tidak bisa dihitung ulang.
    /// </summary>
    public async Task<Result<RunDetailResponse>> CreateRunAsync(int year, int month, string byName, CancellationToken ct = default)
    {
        if (month is < 1 or > 12 || year is < 2000 or > 2100) return Result<RunDetailResponse>.Invalid("Periode tidak valid.");
        if (new DateOnly(year, month, 1) > Today) return Result<RunDetailResponse>.Invalid("Periode tersebut belum dimulai.");

        var run = await db.Runs.Include(r => r.Payslips).SingleOrDefaultAsync(r => r.Year == year && r.Month == month, ct);
        if (run?.Status == RunStatus.Finalized)
            return Result<RunDetailResponse>.Conflict("Penggajian periode ini sudah final dan tidak bisa dihitung ulang.");

        IReadOnlyList<EmployeeInfo> people;
        IReadOnlyList<AttendanceSummary> summary;
        try
        {
            people = await employees.ListAllAsync(ct);
            summary = await attendance.MonthSummaryAsync(year, month, ct);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Data karyawan atau absensi tidak bisa diambil");
            return Result<RunDetailResponse>.Unavailable("Employee atau Attendance service tidak bisa dihubungi.");
        }

        var salaries = await db.Salaries.AsNoTracking().ToDictionaryAsync(s => s.EmployeeId, ct);
        var attendanceByEmployee = summary.ToDictionary(s => s.EmployeeId);
        var workingDays = PayrollCalculator.WorkingDaysInMonth(year, month);

        var payslips = new List<Payslip>();
        var skipped = new List<string>();
        foreach (var e in people.Where(p => p.IsPayable).OrderBy(p => p.EmployeeNumber))
        {
            if (!salaries.TryGetValue(e.Id, out var salary))
            {
                skipped.Add($"{e.EmployeeNumber} {e.FullName}");
                continue;
            }

            var a = attendanceByEmployee.GetValueOrDefault(e.Id) ?? new AttendanceSummary(e.Id, 0, 0, 0);
            var pay = calculator.Calculate(new PayInput(
                salary.BaseSalary, salary.FixedAllowance, salary.MealAllowancePerDay,
                workingDays, a.PresentDays, a.LateMinutes, a.UnpaidLeaveDays));

            payslips.Add(new Payslip
            {
                EmployeeId = e.Id,
                UserId = e.UserId,
                EmployeeNumber = e.EmployeeNumber,
                EmployeeName = e.FullName,
                Email = e.Email,
                DepartmentName = e.DepartmentName,
                PositionName = e.PositionName,
                WorkingDays = workingDays,
                PresentDays = Math.Min(a.PresentDays, workingDays),
                LateMinutes = a.LateMinutes,
                UnpaidLeaveDays = Math.Min(a.UnpaidLeaveDays, workingDays),
                BaseSalary = pay.BaseSalary,
                FixedAllowance = pay.FixedAllowance,
                MealAllowance = pay.MealAllowance,
                GrossPay = pay.GrossPay,
                UnpaidLeaveDeduction = pay.UnpaidLeaveDeduction,
                LateDeduction = pay.LateDeduction,
                BpjsKesehatan = pay.BpjsKesehatan,
                BpjsJht = pay.BpjsJht,
                BpjsJp = pay.BpjsJp,
                IncomeTax = pay.IncomeTax,
                TotalDeductions = pay.TotalDeductions,
                NetPay = pay.NetPay,
            });
        }

        if (payslips.Count == 0)
            return Result<RunDetailResponse>.Invalid("Belum ada karyawan aktif yang data gajinya sudah diisi.");

        if (run is null)
        {
            run = new PayrollRun { Year = year, Month = month };
            db.Runs.Add(run);
        }
        else
        {
            db.Payslips.RemoveRange(run.Payslips);
            run.Payslips.Clear();
        }

        run.WorkingDays = workingDays;
        run.CreatedAt = UtcNow;
        run.CreatedByName = byName;
        db.Payslips.AddRange(payslips); // Id sudah diisi, jadi harus ditandai Added secara eksplisit
        run.Payslips.AddRange(payslips);
        run.EmployeeCount = payslips.Count;
        run.TotalGross = payslips.Sum(p => p.GrossPay);
        run.TotalDeductions = payslips.Sum(p => p.TotalDeductions);
        run.TotalNet = payslips.Sum(p => p.NetPay);
        db.AddAudit("payroll", AuditActions.PayrollRunCalculated, ActorOr(byName), "PayrollRun", run.Id.ToString(),
            PeriodLabel(year, month),
            $"Menghitung gaji {PeriodLabel(year, month)}: {run.EmployeeCount} karyawan, total bersih {AuditChanges.Rupiah(run.TotalNet)}",
            UtcNow);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // Index unik (Year, Month): dua orang menghitung periode yang sama bersamaan.
            return Result<RunDetailResponse>.Conflict("Penggajian periode ini sedang dihitung oleh pengguna lain. Coba lagi.");
        }

        return Result<RunDetailResponse>.Ok(Detail(run, skipped));
    }

    public async Task<Result<RunDetailResponse>> FinalizeAsync(Guid id, string byName, CancellationToken ct = default)
    {
        var run = await db.Runs.Include(r => r.Payslips).SingleOrDefaultAsync(r => r.Id == id, ct);
        if (run is null) return Result<RunDetailResponse>.NotFound();
        if (run.Status == RunStatus.Finalized) return Result<RunDetailResponse>.Conflict("Penggajian ini sudah final.");

        run.Status = RunStatus.Finalized;
        run.FinalizedAt = UtcNow;
        run.FinalizedByName = byName;

        // Event ditulis ke outbox dalam SaveChanges yang sama: status final dan event tersimpan bersama.
        foreach (var p in run.Payslips.Where(p => !string.IsNullOrWhiteSpace(p.Email)))
        {
            db.AddEvent(EventNames.PayslipIssued,
                new PayslipIssued(p.Id, p.EmployeeId, p.EmployeeName, p.Email, run.Year, run.Month, p.NetPay),
                UtcNow);
        }
        db.AddAudit("payroll", AuditActions.PayrollRunFinalized, ActorOr(byName), "PayrollRun", run.Id.ToString(),
            PeriodLabel(run.Year, run.Month),
            $"Memfinalkan gaji {PeriodLabel(run.Year, run.Month)}: {run.EmployeeCount} slip gaji, total bersih {AuditChanges.Rupiah(run.TotalNet)}",
            UtcNow, new AuditChanges().Add("Status", "Draft", "Final"));

        await db.SaveChangesAsync(ct);
        return Result<RunDetailResponse>.Ok(Detail(run, []));
    }

    public Task<List<RunResponse>> ListRunsAsync(CancellationToken ct = default) =>
        db.Runs.AsNoTracking()
            .OrderByDescending(r => r.Year).ThenByDescending(r => r.Month)
            .Select(ToRunResponse)
            .ToListAsync(ct);

    public async Task<RunDetailResponse?> GetRunAsync(Guid id, CancellationToken ct = default)
    {
        var run = await db.Runs.AsNoTracking().Include(r => r.Payslips).SingleOrDefaultAsync(r => r.Id == id, ct);
        return run is null ? null : Detail(run, []);
    }

    /// <summary>Slip gaji final milik user yang login.</summary>
    public Task<List<PayslipResponse>> MineAsync(Guid userId, CancellationToken ct = default) =>
        db.Payslips.AsNoTracking()
            .Where(p => p.UserId == userId && p.Run.Status == RunStatus.Finalized)
            .OrderByDescending(p => p.Run.Year).ThenByDescending(p => p.Run.Month)
            .Select(ToPayslipResponse)
            .ToListAsync(ct);

    /// <summary>
    /// Admin/HR bisa membuka slip mana pun. Karyawan hanya slip final miliknya; selain itu dianggap tidak ada.
    /// </summary>
    public Task<PayslipResponse?> GetPayslipAsync(Guid id, Guid userId, bool isAdminOrHr, CancellationToken ct = default) =>
        db.Payslips.AsNoTracking()
            .Where(p => p.Id == id && (isAdminOrHr || (p.UserId == userId && p.Run.Status == RunStatus.Finalized)))
            .Select(ToPayslipResponse)
            .SingleOrDefaultAsync(ct);

    private static RunDetailResponse Detail(PayrollRun run, IReadOnlyList<string> skipped)
    {
        foreach (var p in run.Payslips) p.Run = run;
        return new RunDetailResponse(
            ToRunResponseFn(run),
            run.Payslips.OrderBy(p => p.EmployeeNumber).Select(ToPayslipResponseFn).ToList(),
            skipped);
    }
}
