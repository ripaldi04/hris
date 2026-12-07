using System.Linq.Expressions;
using HRIS.BuildingBlocks.Audit;
using HRIS.Employee.Api.Contracts;
using HRIS.Employee.Api.Data;
using HRIS.Employee.Api.Domain;
using Microsoft.EntityFrameworkCore;
using EmployeeEntity = HRIS.Employee.Api.Domain.Employee;

namespace HRIS.Employee.Api.Services;

public class EmployeeService(AppDbContext db, TimeProvider clock, IAuditContext? auditContext = null)
{
    private const string Service = "employee";
    private AuditActor Actor => auditContext?.Actor ?? AuditActor.System;

    public static string StatusLabel(EmploymentStatus s) => s switch
    {
        EmploymentStatus.Active => "Aktif",
        EmploymentStatus.OnLeave => "Cuti panjang",
        EmploymentStatus.Resigned => "Mengundurkan diri",
        EmploymentStatus.Terminated => "Diberhentikan",
        _ => s.ToString(),
    };

    public const int MaxPageSize = 100;

    private static readonly Expression<Func<EmployeeEntity, EmployeeResponse>> ToResponse = e =>
        new EmployeeResponse(
            e.Id, e.EmployeeNumber, e.FullName, e.Email, e.Phone, e.HireDate, e.Status.ToString(),
            e.DepartmentId, e.Department.Name, e.PositionId, e.Position.Name, e.UserId);

    public async Task<PagedResult<EmployeeResponse>> ListAsync(EmployeeQuery q, CancellationToken ct = default)
    {
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, MaxPageSize);

        var query = db.Employees.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(e => e.FullName.Contains(s) || e.Email.Contains(s) || e.EmployeeNumber.Contains(s));
        }
        if (q.DepartmentId is not null) query = query.Where(e => e.DepartmentId == q.DepartmentId);
        if (q.Status is not null) query = query.Where(e => e.Status == q.Status);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(e => e.EmployeeNumber)
            .Skip((page - 1) * size).Take(size)
            .Select(ToResponse)
            .ToListAsync(ct);

        return new PagedResult<EmployeeResponse>(items, page, size, total);
    }

    public Task<EmployeeResponse?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.Employees.AsNoTracking().Where(e => e.Id == id).Select(ToResponse).SingleOrDefaultAsync(ct);

    public Task<EmployeeResponse?> GetByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        db.Employees.AsNoTracking().Where(e => e.UserId == userId).Select(ToResponse).SingleOrDefaultAsync(ct);

    public async Task<Result<EmployeeResponse>> CreateAsync(EmployeeRequest req, CancellationToken ct = default)
    {
        var entity = new EmployeeEntity { CreatedAt = Now };
        var error = await ApplyAsync(entity, req, ct);
        if (error is not null) return error;

        entity.EmployeeNumber = await NextEmployeeNumberAsync(ct);
        db.Employees.Add(entity);
        var (dept, pos) = await NamesAsync(entity.PositionId, ct);
        db.AddAudit(Service, AuditActions.EmployeeCreated, Actor, "Employee", entity.Id.ToString(), entity.FullName,
            $"Menambah karyawan {entity.FullName} ({entity.EmployeeNumber}) sebagai {pos}, {dept}", Now, employeeId: entity.Id);
        await db.SaveChangesAsync(ct);
        return Result<EmployeeResponse>.Ok((await GetAsync(entity.Id, ct))!);
    }

    public async Task<Result<EmployeeResponse>> UpdateAsync(Guid id, EmployeeRequest req, CancellationToken ct = default)
    {
        var entity = await db.Employees.FindAsync([id], ct);
        if (entity is null) return Result<EmployeeResponse>.NotFound();
        var before = (await GetAsync(id, ct))!;

        var error = await ApplyAsync(entity, req, ct);
        if (error is not null) return error;

        var (dept, pos) = await NamesAsync(entity.PositionId, ct);
        var changes = new AuditChanges()
            .Add("Nama", before.FullName, entity.FullName)
            .Add("Email", before.Email, entity.Email)
            .Add("Telepon", before.Phone, entity.Phone)
            .Date("Tanggal masuk", before.HireDate, entity.HireDate)
            .Add("Departemen", before.DepartmentName, dept)
            .Add("Jabatan", before.PositionName, pos)
            .Add("Akun login", before.UserId is null ? null : "Terhubung", entity.UserId is null ? null : "Terhubung");
        if (changes.Any)
            db.AddAudit(Service, AuditActions.EmployeeUpdated, Actor, "Employee", entity.Id.ToString(), entity.FullName,
                $"Mengubah data karyawan {entity.FullName}", Now, changes, entity.Id);

        await db.SaveChangesAsync(ct);
        return Result<EmployeeResponse>.Ok((await GetAsync(id, ct))!);
    }

    public async Task<Result<EmployeeResponse>> SetStatusAsync(Guid id, EmploymentStatus status, CancellationToken ct = default)
    {
        var entity = await db.Employees.FindAsync([id], ct);
        if (entity is null) return Result<EmployeeResponse>.NotFound();
        if (!Enum.IsDefined(status)) return Result<EmployeeResponse>.Invalid("Status tidak dikenal.");

        var previous = entity.Status;
        entity.Status = status;
        entity.UpdatedAt = Now;
        if (previous != status)
            db.AddAudit(Service, AuditActions.EmployeeStatusChanged, Actor, "Employee", entity.Id.ToString(), entity.FullName,
                $"Mengubah status {entity.FullName} menjadi {StatusLabel(status)}", Now,
                new AuditChanges().Add("Status", StatusLabel(previous), StatusLabel(status)), entity.Id);
        await db.SaveChangesAsync(ct);
        return Result<EmployeeResponse>.Ok((await GetAsync(id, ct))!);
    }

    /// <summary>Validasi lalu salin isi request ke entity. Mengembalikan error, atau null bila valid.</summary>
    private async Task<Result<EmployeeResponse>?> ApplyAsync(EmployeeEntity entity, EmployeeRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Employees.AnyAsync(e => e.Email == email && e.Id != entity.Id, ct))
            return Result<EmployeeResponse>.Conflict("Email sudah dipakai karyawan lain.");

        if (req.UserId is not null && await db.Employees.AnyAsync(e => e.UserId == req.UserId && e.Id != entity.Id, ct))
            return Result<EmployeeResponse>.Conflict("Akun login ini sudah terhubung ke karyawan lain.");

        var position = await db.Positions.Include(p => p.Department).SingleOrDefaultAsync(p => p.Id == req.PositionId, ct);
        if (position is null || position.DepartmentId != req.DepartmentId)
            return Result<EmployeeResponse>.Invalid("Jabatan tidak ditemukan di departemen tersebut.");

        var positionChanged = entity.PositionId != req.PositionId;
        if (positionChanged && (!position.IsActive || !position.Department.IsActive))
            return Result<EmployeeResponse>.Invalid("Departemen atau jabatan sudah nonaktif.");

        if (req.HireDate > DateOnly.FromDateTime(Now.AddYears(1)))
            return Result<EmployeeResponse>.Invalid("Tanggal masuk terlalu jauh di masa depan.");

        entity.FullName = req.FullName.Trim();
        entity.Email = email;
        entity.Phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim();
        entity.HireDate = req.HireDate;
        entity.DepartmentId = req.DepartmentId;
        entity.PositionId = req.PositionId;
        entity.UserId = req.UserId;
        entity.UpdatedAt = Now;
        return null;
    }

    private async Task<(string Department, string Position)> NamesAsync(int positionId, CancellationToken ct)
    {
        var p = await db.Positions.Where(x => x.Id == positionId)
            .Select(x => new { Dept = x.Department.Name, x.Name }).SingleAsync(ct);
        return (p.Dept, p.Name);
    }

    private async Task<string> NextEmployeeNumberAsync(CancellationToken ct)
    {
        var last = await db.Employees
            .Where(e => e.EmployeeNumber.StartsWith("EMP-"))
            .OrderByDescending(e => e.EmployeeNumber)
            .Select(e => e.EmployeeNumber)
            .FirstOrDefaultAsync(ct);

        var next = last is not null && int.TryParse(last[4..], out var n) ? n + 1 : 1;
        return $"EMP-{next:D5}";
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
}
