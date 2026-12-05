using System.Linq.Expressions;
using HRIS.Employee.Api.Contracts;
using HRIS.Employee.Api.Data;
using HRIS.Employee.Api.Domain;
using Microsoft.EntityFrameworkCore;
using EmployeeEntity = HRIS.Employee.Api.Domain.Employee;

namespace HRIS.Employee.Api.Services;

public class EmployeeService(AppDbContext db, TimeProvider clock)
{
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
        await db.SaveChangesAsync(ct);
        return Result<EmployeeResponse>.Ok((await GetAsync(entity.Id, ct))!);
    }

    public async Task<Result<EmployeeResponse>> UpdateAsync(Guid id, EmployeeRequest req, CancellationToken ct = default)
    {
        var entity = await db.Employees.FindAsync([id], ct);
        if (entity is null) return Result<EmployeeResponse>.NotFound();

        var error = await ApplyAsync(entity, req, ct);
        if (error is not null) return error;

        await db.SaveChangesAsync(ct);
        return Result<EmployeeResponse>.Ok((await GetAsync(id, ct))!);
    }

    public async Task<Result<EmployeeResponse>> SetStatusAsync(Guid id, EmploymentStatus status, CancellationToken ct = default)
    {
        var entity = await db.Employees.FindAsync([id], ct);
        if (entity is null) return Result<EmployeeResponse>.NotFound();
        if (!Enum.IsDefined(status)) return Result<EmployeeResponse>.Invalid("Status tidak dikenal.");

        entity.Status = status;
        entity.UpdatedAt = Now;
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
