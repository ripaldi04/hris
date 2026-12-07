using System.Globalization;
using System.Security.Claims;
using HRIS.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace HRIS.BuildingBlocks.Audit;

/// <summary>Satu field yang berubah: nilai sebelum dan sesudah, sudah dalam bentuk teks yang mudah dibaca.</summary>
public record AuditChange(string Field, string? Before, string? After);

/// <summary>
/// Catatan aktivitas penting (siapa melakukan apa, kapan, terhadap data apa, dan apa yang berubah).
/// Dikirim tiap service lewat outbox ke antrean audit, lalu disimpan Audit service. Catatan tidak pernah diubah atau dihapus.
/// </summary>
/// <param name="Service">Nama service asal, misalnya "payroll".</param>
/// <param name="Action">Kode aksi, misalnya "salary.updated". Daftar ada di <see cref="AuditActions"/>.</param>
/// <param name="ActorId">Id user yang melakukan aksi (null untuk aksi sistem).</param>
/// <param name="EntityType">Jenis data, misalnya "Employee", "Salary", "User".</param>
/// <param name="EntityId">Id data yang diubah.</param>
/// <param name="EntityName">Nama yang mudah dibaca, misalnya nama karyawan.</param>
/// <param name="EmployeeId">Karyawan yang terkait (bila ada), untuk menampilkan riwayat di halaman karyawan.</param>
/// <param name="Summary">Kalimat ringkas, misalnya "Mengubah gaji Agus Setiawan".</param>
public record AuditRecorded(
    string Service,
    string Action,
    Guid? ActorId,
    string ActorName,
    string EntityType,
    string EntityId,
    string? EntityName,
    Guid? EmployeeId,
    string Summary,
    IReadOnlyList<AuditChange> Changes,
    DateTime OccurredAt);

/// <summary>Kode aksi yang dicatat. Hanya boleh ditambah, supaya catatan lama tetap terbaca.</summary>
public static class AuditActions
{
    public const string EmployeeCreated = "employee.created";
    public const string EmployeeUpdated = "employee.updated";
    public const string EmployeeStatusChanged = "employee.status-changed";
    public const string DepartmentCreated = "department.created";
    public const string DepartmentUpdated = "department.updated";
    public const string DepartmentDeleted = "department.deleted";
    public const string PositionCreated = "position.created";
    public const string PositionUpdated = "position.updated";
    public const string PositionDeleted = "position.deleted";
    public const string SalaryUpdated = "salary.updated";
    public const string PayrollRunCalculated = "payroll.run-calculated";
    public const string PayrollRunFinalized = "payroll.run-finalized";
    public const string LeaveReviewed = "leave.reviewed";
    public const string UserInvited = "user.invited";
    public const string UserCreated = "user.created";
    public const string UserRolesChanged = "user.roles-changed";
    public const string UserActivated = "user.activated";
    public const string UserDeactivated = "user.deactivated";
    public const string UserMfaReset = "user.mfa-reset";
    public const string PasswordSet = "user.password-set";
    public const string MfaEnabled = "user.mfa-enabled";
    public const string MfaDisabled = "user.mfa-disabled";
}

/// <summary>Pelaku aksi.</summary>
public record AuditActor(Guid? Id, string Name)
{
    public static readonly AuditActor System = new(null, "Sistem");

    public static AuditActor From(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true) return System;
        var id = Guid.TryParse(user.FindFirstValue("sub"), out var g) ? g : (Guid?)null;
        var name = user.FindFirstValue("name") ?? user.FindFirstValue("email") ?? "Tanpa nama";
        return new AuditActor(id, name);
    }
}

/// <summary>Pelaku aksi untuk request yang sedang berjalan (dari token JWT).</summary>
public interface IAuditContext
{
    AuditActor Actor { get; }
}

public sealed class HttpAuditContext(IHttpContextAccessor http) : IAuditContext
{
    public AuditActor Actor => AuditActor.From(http.HttpContext?.User);
}

/// <summary>Daftar perubahan; field yang nilainya sama tidak dicatat.</summary>
public sealed class AuditChanges
{
    private static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");
    private readonly List<AuditChange> _items = [];

    public IReadOnlyList<AuditChange> Items => _items;
    public bool Any => _items.Count > 0;

    public AuditChanges Add(string field, string? before, string? after)
    {
        if (!string.Equals(before ?? "", after ?? "", StringComparison.Ordinal))
            _items.Add(new AuditChange(field, Blank(before), Blank(after)));
        return this;
    }

    public AuditChanges Money(string field, decimal? before, decimal? after) =>
        Add(field, before is null ? null : Rupiah(before.Value), after is null ? null : Rupiah(after.Value));

    public AuditChanges Date(string field, DateOnly? before, DateOnly? after) =>
        Add(field, before?.ToString("d MMMM yyyy", Id), after?.ToString("d MMMM yyyy", Id));

    public AuditChanges Flag(string field, bool? before, bool? after) =>
        Add(field, before is null ? null : before.Value ? "Ya" : "Tidak", after is null ? null : after.Value ? "Ya" : "Tidak");

    public static string Rupiah(decimal value) => "Rp " + decimal.Round(value, 0).ToString("N0", Id);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

public static class AuditExtensions
{
    public const string EventName = EventNames.AuditRecorded;

    /// <summary>Menambah catatan audit ke outbox; ikut tersimpan (dan ikut batal) bersama perubahan datanya.</summary>
    public static void AddAudit(
        this IHasOutbox db,
        string service,
        string action,
        AuditActor actor,
        string entityType,
        string entityId,
        string? entityName,
        string summary,
        DateTime occurredAtUtc,
        AuditChanges? changes = null,
        Guid? employeeId = null)
    {
        var e = new AuditRecorded(service, action, actor.Id, actor.Name, entityType, entityId, entityName, employeeId,
            summary, changes?.Items ?? [], occurredAtUtc);
        db.AddEvent(EventName, e, occurredAtUtc);
    }

    /// <summary>Mendaftarkan <see cref="IAuditContext"/> yang membaca pelaku dari token JWT request.</summary>
    public static IServiceCollection AddAuditContext(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IAuditContext, HttpAuditContext>();
        return services;
    }
}
