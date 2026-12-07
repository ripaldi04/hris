using System.Text.Json;
using HRIS.Audit.Api.Data;
using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Audit.Api.Services;

/// <summary>Satu catatan aktivitas.</summary>
public record AuditLogResponse(
    Guid Id,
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

/// <summary>
/// Filter log aktivitas. <c>Search</c> mencari di ringkasan, nama pelaku, dan nama data.
/// <c>Action</c> boleh berupa awalan diakhiri titik, misalnya <c>user.</c> untuk semua aksi akun.
/// Waktu dalam UTC; <c>To</c> eksklusif.
/// </summary>
public record AuditQuery(
    string? Search = null,
    Guid? ActorId = null,
    string? Service = null,
    string? Action = null,
    string? EntityType = null,
    string? EntityId = null,
    Guid? EmployeeId = null,
    DateTime? From = null,
    DateTime? To = null,
    int Page = 1,
    int PageSize = 25);

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public class AuditReader(AppDbContext db)
{
    public const int MaxPageSize = 100;

    public async Task<PagedResult<AuditLogResponse>> SearchAsync(AuditQuery q, CancellationToken ct = default)
    {
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, MaxPageSize);

        var query = db.Logs.AsNoTracking();
        if (q.ActorId is { } actor) query = query.Where(l => l.ActorId == actor);
        if (q.EmployeeId is { } employee) query = query.Where(l => l.EmployeeId == employee);
        if (!string.IsNullOrWhiteSpace(q.Service)) query = query.Where(l => l.Service == q.Service.Trim());
        if (!string.IsNullOrWhiteSpace(q.EntityType)) query = query.Where(l => l.EntityType == q.EntityType.Trim());
        if (!string.IsNullOrWhiteSpace(q.EntityId)) query = query.Where(l => l.EntityId == q.EntityId.Trim());
        if (!string.IsNullOrWhiteSpace(q.Action))
        {
            var action = q.Action.Trim();
            query = action.EndsWith('.')
                ? query.Where(l => l.Action.StartsWith(action))
                : query.Where(l => l.Action == action);
        }
        if (q.From is { } from) query = query.Where(l => l.OccurredAt >= from);
        if (q.To is { } to) query = query.Where(l => l.OccurredAt < to);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(l => l.Summary.Contains(s) || l.ActorName.Contains(s) || (l.EntityName != null && l.EntityName.Contains(s)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(l => l.OccurredAt).ThenByDescending(l => l.ReceivedAt)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(ct);
        return new PagedResult<AuditLogResponse>(rows.Select(ToResponse).ToList(), page, size, total);
    }

    private static AuditLogResponse ToResponse(AuditLog l) => new(
        l.Id, l.Service, l.Action, l.ActorId, l.ActorName, l.EntityType, l.EntityId, l.EntityName, l.EmployeeId, l.Summary,
        ReadChanges(l.ChangesJson), l.OccurredAt);

    private static IReadOnlyList<AuditChange> ReadChanges(string json)
    {
        try { return JsonSerializer.Deserialize<List<AuditChange>>(json, OutboxExtensions.Json) ?? []; }
        catch (JsonException) { return []; }
    }
}
