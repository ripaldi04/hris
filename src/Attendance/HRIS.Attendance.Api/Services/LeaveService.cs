using HRIS.BuildingBlocks.Audit;
using System.Linq.Expressions;
using HRIS.Attendance.Api.Contracts;
using HRIS.Attendance.Api.Data;
using HRIS.Attendance.Api.Domain;
using HRIS.BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Attendance.Api.Services;

public class LeaveService(AppDbContext db, WorkCalendar calendar, IEmployeeDirectory directory)
{
    public const int MaxDaysPerRequest = 30;

    public static readonly Expression<Func<LeaveRequest, LeaveResponse>> ToResponse = l =>
        new LeaveResponse(
            l.Id, l.Employee.EmployeeId, l.Employee.EmployeeNumber, l.Employee.EmployeeName, l.Employee.DepartmentName,
            l.Type.ToString(), l.StartDate, l.EndDate, l.WorkingDays, l.Reason, l.Status.ToString(),
            l.ReviewedByName, l.ReviewedAt, l.ReviewNote, l.CreatedAt);

    public static readonly Func<LeaveRequest, LeaveResponse> ToResponseFn = ToResponse.Compile();

    public async Task<Result<LeaveResponse>> CreateAsync(Guid userId, LeaveCreateRequest req, CancellationToken ct = default)
    {
        var employee = await directory.GetCurrentAsync(ct);
        if (employee is null) return Result<LeaveResponse>.Conflict(AttendanceService.NotLinked);
        if (!employee.IsActive) return Result<LeaveResponse>.Conflict("Status kepegawaian tidak aktif.");

        if (!Enum.IsDefined(req.Type)) return Result<LeaveResponse>.Invalid("Jenis cuti tidak dikenal.");
        if (req.EndDate < req.StartDate) return Result<LeaveResponse>.Invalid("Tanggal selesai tidak boleh sebelum tanggal mulai.");
        if (req.StartDate < calendar.Today) return Result<LeaveResponse>.Invalid("Tanggal mulai tidak boleh di masa lalu.");
        if (req.StartDate.Year != req.EndDate.Year) return Result<LeaveResponse>.Invalid("Pisahkan pengajuan cuti yang melewati pergantian tahun.");

        var days = WorkCalendar.WorkingDaysBetween(req.StartDate, req.EndDate);
        if (days == 0) return Result<LeaveResponse>.Invalid("Rentang tanggal tidak berisi hari kerja.");
        if (days > MaxDaysPerRequest) return Result<LeaveResponse>.Invalid($"Maksimal {MaxDaysPerRequest} hari kerja per pengajuan.");

        var overlaps = await db.Leaves.AnyAsync(l =>
            l.UserId == userId &&
            (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Approved) &&
            l.StartDate <= req.EndDate && l.EndDate >= req.StartDate, ct);
        if (overlaps) return Result<LeaveResponse>.Conflict("Sudah ada pengajuan cuti di tanggal tersebut.");

        if (req.Type == LeaveType.Annual)
        {
            var balance = await BalanceAsync(userId, req.StartDate.Year, ct);
            if (days > balance.Remaining)
                return Result<LeaveResponse>.Invalid($"Sisa cuti tahunan {balance.Remaining} hari, pengajuan {days} hari.");
        }

        var leave = new LeaveRequest
        {
            UserId = userId,
            Employee = employee.ToSnapshot(),
            EmployeeEmail = employee.Email,
            Type = req.Type,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            WorkingDays = days,
            Reason = req.Reason.Trim(),
            CreatedAt = calendar.UtcNow,
        };
        db.Leaves.Add(leave);
        await db.SaveChangesAsync(ct);
        return Result<LeaveResponse>.Ok(ToResponseFn(leave));
    }

    private static readonly System.Globalization.CultureInfo IdCulture = System.Globalization.CultureInfo.GetCultureInfo("id-ID");

    public async Task<Result<LeaveResponse>> CancelAsync(Guid userId, Guid id, CancellationToken ct = default)
    {
        var leave = await db.Leaves.SingleOrDefaultAsync(l => l.Id == id && l.UserId == userId, ct);
        if (leave is null) return Result<LeaveResponse>.NotFound();
        if (leave.Status != LeaveStatus.Pending)
            return Result<LeaveResponse>.Conflict("Hanya pengajuan yang masih menunggu yang bisa dibatalkan.");

        leave.Status = LeaveStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        return Result<LeaveResponse>.Ok(ToResponseFn(leave));
    }

    /// <summary>Menyetujui atau menolak pengajuan. Peninjau tidak boleh meninjau pengajuannya sendiri.</summary>
    public async Task<Result<LeaveResponse>> ReviewAsync(Guid reviewerId, string reviewerName, Guid id, bool approve, string? note, CancellationToken ct = default)
    {
        var leave = await db.Leaves.SingleOrDefaultAsync(l => l.Id == id, ct);
        if (leave is null) return Result<LeaveResponse>.NotFound();
        if (leave.UserId == reviewerId) return Result<LeaveResponse>.Conflict("Anda tidak bisa meninjau pengajuan cuti sendiri.");
        if (leave.Status != LeaveStatus.Pending) return Result<LeaveResponse>.Conflict("Pengajuan ini sudah ditinjau atau dibatalkan.");

        if (approve && leave.Type == LeaveType.Annual)
        {
            var balance = await BalanceAsync(leave.UserId, leave.StartDate.Year, ct);
            // Pengajuan ini sendiri masih terhitung "pending", jadi dikeluarkan dari perhitungan.
            if (leave.WorkingDays > balance.AnnualQuota - balance.Used)
                return Result<LeaveResponse>.Conflict("Sisa cuti tahunan karyawan tidak mencukupi.");
        }

        leave.Status = approve ? LeaveStatus.Approved : LeaveStatus.Rejected;
        leave.ReviewedByUserId = reviewerId;
        leave.ReviewedByName = reviewerName;
        leave.ReviewedAt = calendar.UtcNow;
        leave.ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        // Disimpan bersama perubahan status (outbox), lalu dikirim ke RabbitMQ untuk email ke karyawan.
        if (!string.IsNullOrWhiteSpace(leave.EmployeeEmail))
        {
            db.AddEvent(EventNames.LeaveReviewed, new LeaveReviewed(
                leave.Id, leave.Employee.EmployeeId, leave.Employee.EmployeeName, leave.EmployeeEmail,
                leave.Type.ToString(), leave.StartDate, leave.EndDate, leave.WorkingDays,
                approve, reviewerName, leave.ReviewNote), calendar.UtcNow);
        }

        var typeLabel = leave.Type switch
        {
            LeaveType.Annual => "cuti tahunan",
            LeaveType.Sick => "cuti sakit",
            LeaveType.Unpaid => "cuti di luar tanggungan",
            _ => "cuti",
        };
        var range = leave.StartDate == leave.EndDate
            ? leave.StartDate.ToString("d MMM yyyy", IdCulture)
            : $"{leave.StartDate.ToString("d MMM yyyy", IdCulture)} – {leave.EndDate.ToString("d MMM yyyy", IdCulture)}";
        db.AddAudit("attendance", AuditActions.LeaveReviewed, new AuditActor(reviewerId, reviewerName), "Leave", leave.Id.ToString(),
            leave.Employee.EmployeeName,
            $"{(approve ? "Menyetujui" : "Menolak")} {typeLabel} {leave.Employee.EmployeeName} ({range}, {leave.WorkingDays} hari kerja)",
            calendar.UtcNow, new AuditChanges().Add("Status", "Menunggu", approve ? "Disetujui" : "Ditolak").Add("Catatan", null, leave.ReviewNote),
            leave.Employee.EmployeeId);
        await db.SaveChangesAsync(ct);
        return Result<LeaveResponse>.Ok(ToResponseFn(leave));
    }

    public Task<List<LeaveResponse>> MineAsync(Guid userId, CancellationToken ct = default) =>
        db.Leaves.AsNoTracking()
            .Where(l => l.UserId == userId)
            .OrderByDescending(l => l.StartDate)
            .Select(ToResponse)
            .ToListAsync(ct);

    public async Task<PagedResult<LeaveResponse>> ListAsync(LeaveStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var q = db.Leaves.AsNoTracking().AsQueryable();
        if (status is not null) q = q.Where(l => l.Status == status);

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(l => l.Status == LeaveStatus.Pending ? 0 : 1)
            .ThenByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(ToResponse).ToListAsync(ct);
        return new PagedResult<LeaveResponse>(items, page, pageSize, total);
    }

    public async Task<LeaveBalanceResponse> BalanceAsync(Guid userId, int year, CancellationToken ct = default)
    {
        // Rentang tanggal (bukan StartDate.Year == year) supaya index (UserId, StartDate) bisa dipakai.
        var from = new DateOnly(year, 1, 1);
        var to = from.AddYears(1);
        var annual = await db.Leaves.AsNoTracking()
            .Where(l => l.UserId == userId && l.Type == LeaveType.Annual && l.StartDate >= from && l.StartDate < to &&
                        (l.Status == LeaveStatus.Approved || l.Status == LeaveStatus.Pending))
            .Select(l => new { l.Status, l.WorkingDays })
            .ToListAsync(ct);

        var quota = calendar.Options.AnnualLeaveDays;
        var used = annual.Where(l => l.Status == LeaveStatus.Approved).Sum(l => l.WorkingDays);
        var pending = annual.Where(l => l.Status == LeaveStatus.Pending).Sum(l => l.WorkingDays);
        return new LeaveBalanceResponse(year, quota, used, pending, Math.Max(0, quota - used - pending));
    }
}
