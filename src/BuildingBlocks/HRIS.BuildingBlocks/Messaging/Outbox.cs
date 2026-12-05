using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace HRIS.BuildingBlocks.Messaging;

/// <summary>
/// Event yang menunggu dikirim ke RabbitMQ. Ditulis dalam transaksi yang sama dengan perubahan data,
/// lalu dikirim oleh <see cref="OutboxPublisher{TDb}"/>. Jadi event tidak hilang walaupun RabbitMQ sedang mati,
/// dan tidak ada event untuk perubahan yang gagal disimpan.
/// </summary>
public class OutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nama event, dipakai sebagai routing key.</summary>
    public string Type { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public DateTime OccurredAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

/// <summary>DbContext yang punya tabel outbox.</summary>
public interface IHasOutbox
{
    DbSet<OutboxMessage> Outbox { get; }
}

public static class OutboxExtensions
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Menambah event ke outbox. Ikut tersimpan saat SaveChanges dipanggil.</summary>
    public static OutboxMessage AddEvent<T>(this IHasOutbox db, string type, T payload, DateTime occurredAtUtc)
    {
        var message = new OutboxMessage
        {
            Type = type,
            Payload = JsonSerializer.Serialize(payload, Json),
            OccurredAt = occurredAtUtc,
        };
        db.Outbox.Add(message);
        return message;
    }

    public static ModelBuilder AddOutbox(this ModelBuilder b)
    {
        b.Entity<OutboxMessage>(e =>
        {
            e.ToTable("OutboxMessages");
            e.Property(x => x.Type).HasMaxLength(100).IsRequired();
            e.Property(x => x.Payload).IsRequired();
            e.Property(x => x.LastError).HasMaxLength(1000);
            e.HasIndex(x => new { x.PublishedAt, x.OccurredAt });
        });
        return b;
    }
}
