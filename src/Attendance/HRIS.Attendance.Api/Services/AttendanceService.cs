using System.Linq.Expressions;
using HRIS.Attendance.Api.Contracts;
using HRIS.Attendance.Api.Data;
using HRIS.Attendance.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Attendance.Api.Services;

public class AttendanceService(AppDbContext db, WorkCalendar calendar, IEmployeeDirectory directory)
{
    public const string NotLinked = "Akun ini belum terhubung ke data karyawan. Hubungi HR.";

    public static readonly Expression<Func<AttendanceRecord, AttendanceResponse>> ToResponse = a =>
        new AttendanceResponse(
            a.Id, a.Employee.EmployeeId, a.Employee.EmployeeNumber, a.Employee.EmployeeName, a.Employee.DepartmentName,
            a.WorkDate, a.CheckInAt, a.CheckOutAt, a.IsLate, a.LateMinutes,
            a.CheckOutAt == null ? null : Math.Round((a.CheckOutAt.Value - a.CheckInAt).TotalHours, 2));

    private static readonly Func<AttendanceRecord, AttendanceResponse> ToResponseFn = ToResponse.Compile();

    public async Task<TodayResponse> TodayAsync(Guid userId, CancellationToken ct = default)
    {
        var today = calendar.Today;
        var record = await db.Attendance.AsNoTracking()
            .Where(a => a.UserId == userId && a.WorkDate == today)
            .Select(ToResponse).SingleOrDefaultAsync(ct);
        var leave = await ApprovedLeaveOnAsync(userId, today, ct);

        return new TodayResponse(today, WorkCalendar.IsWorkingDay(today), record,
            leave is null ? null : LeaveService.ToResponseFn(leave),
            calendar.Options.WorkStart, calendar.Options.WorkEnd);
    }

    public async Task<Result<AttendanceResponse>> CheckInAsync(Guid userId, CancellationToken ct = default)
    {
        var employee = await directory.GetCurrentAsync(ct);
        if (employee is null) return Result<AttendanceResponse>.Conflict(NotLinked);
        if (!employee.IsActive) return Result<AttendanceResponse>.Conflict("Status kepegawaian tidak aktif.");

        var today = calendar.Today;
        if (!WorkCalendar.IsWorkingDay(today))
            return Result<AttendanceResponse>.Invalid("Hari ini bukan hari kerja.");

        if (await db.Attendance.AnyAsync(a => a.UserId == userId && a.WorkDate == today, ct))
            return Result<AttendanceResponse>.Conflict("Anda sudah absen masuk hari ini.");

        if (await ApprovedLeaveOnAsync(userId, today, ct) is not null)
            return Result<AttendanceResponse>.Conflict("Anda sedang cuti hari ini.");

        var now = calendar.UtcNow;
        var late = calendar.LateMinutes(now);
        var record = new AttendanceRecord
        {
            UserId = userId,
            Employee = employee.ToSnapshot(),
            WorkDate = today,
            CheckInAt = now,
            IsLate = late > 0,
            LateMinutes = late,
        };
        db.Attendance.Add(record);
        await db.SaveChangesAsync(ct);
        return Result<AttendanceResponse>.Ok(ToResponseFn(record));
    }

    public async Task<Result<AttendanceResponse>> CheckOutAsync(Guid userId, CancellationToken ct = default)
    {
        var today = calendar.Today;
        var record = await db.Attendance.SingleOrDefaultAsync(a => a.UserId == userId && a.WorkDate == today, ct);
        if (record is null) return Result<AttendanceResponse>.Invalid("Anda belum absen masuk hari ini.");
        if (record.CheckOutAt is not null) return Result<AttendanceResponse>.Conflict("Anda sudah absen pulang hari ini.");

        record.CheckOutAt = calendar.UtcNow;
        await db.SaveChangesAsync(ct);
        return Result<AttendanceResponse>.Ok(ToResponseFn(record));
    }

    /// <summary>Riwayat absensi user dalam satu bulan.</summary>
    public Task<List<AttendanceResponse>> MonthAsync(Guid userId, int year, int month, CancellationToken ct = default)
    {
        var from = new DateOnly(year, month, 1);
        var to = from.AddMonths(1);
        return db.Attendance.AsNoTracking()
            .Where(a => a.UserId == userId && a.WorkDate >= from && a.WorkDate < to)
            .OrderByDescending(a => a.WorkDate)
            .Select(ToResponse)
            .ToListAsync(ct);
    }

    /// <summary>Rekap absensi semua karyawan pada satu tanggal (untuk Admin/HR).</summary>
    public async Task<PagedResult<AttendanceResponse>> DailyAsync(DateOnly date, int? departmentId, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var q = db.Attendance.AsNoTracking().Where(a => a.WorkDate == date);
        if (departmentId is not null) q = q.Where(a => a.Employee.DepartmentId == departmentId);

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(a => a.Employee.EmployeeNumber)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(ToResponse).ToListAsync(ct);
        return new PagedResult<AttendanceResponse>(items, page, pageSize, total);
    }

    private Task<LeaveRequest?> ApprovedLeaveOnAsync(Guid userId, DateOnly date, CancellationToken ct) =>
        db.Leaves.AsNoTracking().FirstOrDefaultAsync(l =>
            l.UserId == userId && l.Status == LeaveStatus.Approved && l.StartDate <= date && l.EndDate >= date, ct);
}
