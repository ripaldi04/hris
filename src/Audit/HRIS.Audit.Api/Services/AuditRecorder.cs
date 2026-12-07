using System.Text.Json;
using HRIS.Audit.Api.Data;
using HRIS.BuildingBlocks.Audit;
using HRIS.BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Audit.Api.Services;

public enum RecordOutcome
{
    Saved,

    /// <summary>Pesan ini sudah pernah dicatat.</summary>
    Duplicate,

    /// <summary>Isinya tidak valid; tidak ada gunanya dicoba lagi.</summary>
    Invalid,
}

/// <summary>Menyimpan satu event <c>audit.recorded</c> menjadi <see cref="AuditLog"/>.</summary>
public class AuditRecorder(AppDbContext db, TimeProvider clock, ILogger<AuditRecorder> logger)
{
    public async Task<RecordOutcome> RecordAsync(string messageId, string json, CancellationToken ct = default)
    {
        if (await db.Logs.AnyAsync(l => l.MessageId == messageId, ct))
            return RecordOutcome.Duplicate;

        AuditRecorded? e;
        try
        {
            e = JsonSerializer.Deserialize<AuditRecorded>(json, OutboxExtensions.Json);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Isi catatan audit {MessageId} bukan JSON yang valid", messageId);
            return RecordOutcome.Invalid;
        }

        if (e is null || string.IsNullOrWhiteSpace(e.Action) || string.IsNullOrWhiteSpace(e.Summary)
            || string.IsNullOrWhiteSpace(e.EntityType) || string.IsNullOrWhiteSpace(e.EntityId))
        {
            logger.LogWarning("Catatan audit {MessageId} tidak lengkap", messageId);
            return RecordOutcome.Invalid;
        }

        db.Logs.Add(new AuditLog
        {
            MessageId = Cut(messageId, 100)!,
            Service = Cut(e.Service, 30) ?? "",
            Action = Cut(e.Action, 60)!,
            ActorId = e.ActorId,
            ActorName = Cut(e.ActorName, 150) ?? "Tanpa nama",
            EntityType = Cut(e.EntityType, 50)!,
            EntityId = Cut(e.EntityId, 100)!,
            EntityName = Cut(e.EntityName, 200),
            EmployeeId = e.EmployeeId,
            Summary = Cut(e.Summary, 500)!,
            ChangesJson = JsonSerializer.Serialize(e.Changes ?? [], OutboxExtensions.Json),
            OccurredAt = DateTime.SpecifyKind(e.OccurredAt, DateTimeKind.Utc),
            ReceivedAt = clock.GetUtcNow().UtcDateTime,
        });

        try
        {
            await db.SaveChangesAsync(ct);
            return RecordOutcome.Saved;
        }
        catch (DbUpdateException)
        {
            // Pesan yang sama diproses bersamaan oleh dua consumer: yang kalah cukup dianggap duplikat.
            if (await db.Logs.AsNoTracking().AnyAsync(l => l.MessageId == messageId, ct))
                return RecordOutcome.Duplicate;
            throw;
        }
    }

    private static string? Cut(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= max ? value : value[..max];
}
