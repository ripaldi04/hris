using HRIS.BuildingBlocks.Audit;
using HRIS.Employee.Api.Contracts;
using HRIS.Employee.Api.Data;
using HRIS.Employee.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Employee.Api.Services;

/// <summary>Departemen dan jabatan.</summary>
public class OrganizationService(AppDbContext db, TimeProvider? clock = null, IAuditContext? auditContext = null)
{
    private const string Service = "employee";
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
    private AuditActor Actor => auditContext?.Actor ?? AuditActor.System;

    // ---------- Departemen ----------

    public Task<List<DepartmentResponse>> ListDepartmentsAsync(bool includeInactive, CancellationToken ct = default) =>
        db.Departments
            .Where(d => includeInactive || d.IsActive)
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentResponse(d.Id, d.Code, d.Name, d.IsActive, d.Employees.Count))
            .ToListAsync(ct);

    public Task<DepartmentResponse?> GetDepartmentAsync(int id, CancellationToken ct = default) =>
        db.Departments
            .Where(d => d.Id == id)
            .Select(d => new DepartmentResponse(d.Id, d.Code, d.Name, d.IsActive, d.Employees.Count))
            .SingleOrDefaultAsync(ct);

    public async Task<Result<DepartmentResponse>> SaveDepartmentAsync(int? id, DepartmentRequest req, CancellationToken ct = default)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        Department? dept;
        if (id is null)
        {
            dept = new Department();
            db.Departments.Add(dept);
        }
        else
        {
            dept = await db.Departments.FindAsync([id.Value], ct);
            if (dept is null) return Result<DepartmentResponse>.NotFound();
        }

        if (await db.Departments.AnyAsync(d => d.Code == code && d.Id != dept.Id, ct))
            return Result<DepartmentResponse>.Conflict($"Kode departemen {code} sudah dipakai.");

        var changes = new AuditChanges()
            .Add("Kode", id is null ? null : dept.Code, code)
            .Add("Nama", id is null ? null : dept.Name, req.Name.Trim())
            .Flag("Aktif", id is null ? null : dept.IsActive, req.IsActive);
        dept.Code = code;
        dept.Name = req.Name.Trim();
        dept.IsActive = req.IsActive;
        if (id is null || changes.Any)
        {
            await db.SaveChangesAsync(ct); // Id departemen baru baru ada setelah disimpan
            db.AddAudit(Service, id is null ? AuditActions.DepartmentCreated : AuditActions.DepartmentUpdated, Actor,
                "Department", dept.Id.ToString(), dept.Name,
                id is null ? $"Menambah departemen {dept.Name} ({dept.Code})" : $"Mengubah departemen {dept.Name}", Now, changes);
        }
        await db.SaveChangesAsync(ct);
        return Result<DepartmentResponse>.Ok((await GetDepartmentAsync(dept.Id, ct))!);
    }

    public async Task<Result<bool>> DeleteDepartmentAsync(int id, CancellationToken ct = default)
    {
        var dept = await db.Departments.FindAsync([id], ct);
        if (dept is null) return Result<bool>.NotFound();

        if (await db.Employees.AnyAsync(e => e.DepartmentId == id, ct) || await db.Positions.AnyAsync(p => p.DepartmentId == id, ct))
            return Result<bool>.Conflict("Departemen masih punya jabatan atau karyawan. Nonaktifkan saja.");

        db.Departments.Remove(dept);
        db.AddAudit(Service, AuditActions.DepartmentDeleted, Actor, "Department", dept.Id.ToString(), dept.Name,
            $"Menghapus departemen {dept.Name} ({dept.Code})", Now);
        await db.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }

    // ---------- Jabatan ----------

    public Task<List<PositionResponse>> ListPositionsAsync(int? departmentId, bool includeInactive, CancellationToken ct = default) =>
        db.Positions
            .Where(p => departmentId == null || p.DepartmentId == departmentId)
            .Where(p => includeInactive || p.IsActive)
            .OrderBy(p => p.Department.Name).ThenBy(p => p.Name)
            .Select(p => new PositionResponse(p.Id, p.Code, p.Name, p.IsActive, p.DepartmentId, p.Department.Name))
            .ToListAsync(ct);

    public Task<PositionResponse?> GetPositionAsync(int id, CancellationToken ct = default) =>
        db.Positions
            .Where(p => p.Id == id)
            .Select(p => new PositionResponse(p.Id, p.Code, p.Name, p.IsActive, p.DepartmentId, p.Department.Name))
            .SingleOrDefaultAsync(ct);

    public async Task<Result<PositionResponse>> SavePositionAsync(int? id, PositionRequest req, CancellationToken ct = default)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        Position? pos;
        if (id is null)
        {
            pos = new Position();
            db.Positions.Add(pos);
        }
        else
        {
            pos = await db.Positions.FindAsync([id.Value], ct);
            if (pos is null) return Result<PositionResponse>.NotFound();
        }

        if (!await db.Departments.AnyAsync(d => d.Id == req.DepartmentId, ct))
            return Result<PositionResponse>.Invalid("Departemen tidak ditemukan.");

        if (await db.Positions.AnyAsync(p => p.Code == code && p.Id != pos.Id, ct))
            return Result<PositionResponse>.Conflict($"Kode jabatan {code} sudah dipakai.");

        if (id is not null && pos.DepartmentId != req.DepartmentId &&
            await db.Employees.AnyAsync(e => e.PositionId == pos.Id, ct))
            return Result<PositionResponse>.Conflict("Jabatan masih dipakai karyawan, departemennya tidak bisa dipindah.");

        var deptNames = await db.Departments.Where(d => d.Id == req.DepartmentId || d.Id == pos.DepartmentId)
            .ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        var changes = new AuditChanges()
            .Add("Kode", id is null ? null : pos.Code, code)
            .Add("Nama", id is null ? null : pos.Name, req.Name.Trim())
            .Add("Departemen", id is null ? null : deptNames.GetValueOrDefault(pos.DepartmentId), deptNames[req.DepartmentId])
            .Flag("Aktif", id is null ? null : pos.IsActive, req.IsActive);
        pos.Code = code;
        pos.Name = req.Name.Trim();
        pos.DepartmentId = req.DepartmentId;
        pos.IsActive = req.IsActive;
        if (id is null || changes.Any)
        {
            await db.SaveChangesAsync(ct); // Id jabatan baru baru ada setelah disimpan
            db.AddAudit(Service, id is null ? AuditActions.PositionCreated : AuditActions.PositionUpdated, Actor,
                "Position", pos.Id.ToString(), pos.Name,
                id is null ? $"Menambah jabatan {pos.Name} ({pos.Code})" : $"Mengubah jabatan {pos.Name}", Now, changes);
        }
        await db.SaveChangesAsync(ct);
        return Result<PositionResponse>.Ok((await GetPositionAsync(pos.Id, ct))!);
    }

    public async Task<Result<bool>> DeletePositionAsync(int id, CancellationToken ct = default)
    {
        var pos = await db.Positions.FindAsync([id], ct);
        if (pos is null) return Result<bool>.NotFound();

        if (await db.Employees.AnyAsync(e => e.PositionId == id, ct))
            return Result<bool>.Conflict("Jabatan masih dipakai karyawan. Nonaktifkan saja.");

        db.Positions.Remove(pos);
        db.AddAudit(Service, AuditActions.PositionDeleted, Actor, "Position", pos.Id.ToString(), pos.Name,
            $"Menghapus jabatan {pos.Name} ({pos.Code})", Now);
        await db.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
