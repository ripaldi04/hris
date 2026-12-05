using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HRIS.Notification.Api.Data;

public enum NotificationStatus
{
    Sent = 1,
    Failed = 2,
}

/// <summary>
/// Catatan email per pesan RabbitMQ. MessageId unik, jadi pesan yang terkirim dua kali
/// (RabbitMQ menjamin at-least-once) hanya menghasilkan satu email.
/// </summary>
public class NotificationLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string MessageId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Recipient { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public NotificationStatus Status { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SentAt { get; set; }
}

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<NotificationLog> Logs => Set<NotificationLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<NotificationLog>(e =>
        {
            e.ToTable("NotificationLogs");
            e.Property(x => x.MessageId).HasMaxLength(100).IsRequired();
            e.Property(x => x.EventType).HasMaxLength(100);
            e.Property(x => x.Recipient).HasMaxLength(200);
            e.Property(x => x.Subject).HasMaxLength(300);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Error).HasMaxLength(1000);
            e.HasIndex(x => x.MessageId).IsUnique();
            e.HasIndex(x => x.CreatedAt);
        });
    }
}

/// <summary>Hanya dipakai `dotnet ef` saat membuat migration. Tidak membuka koneksi ke database.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=HRIS_Notification;Trusted_Connection=False")
            .Options);
}
