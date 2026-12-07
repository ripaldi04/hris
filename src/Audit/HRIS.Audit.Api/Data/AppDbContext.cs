using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HRIS.Audit.Api.Data;

/// <summary>
/// Satu aktivitas penting yang dicatat service lain (lewat event <c>audit.recorded</c>).
/// MessageId unik, jadi pesan yang terkirim dua kali (RabbitMQ menjamin at-least-once) hanya tercatat sekali.
/// </summary>
public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string MessageId { get; set; } = "";
    public string Service { get; set; } = "";
    public string Action { get; set; } = "";
    public Guid? ActorId { get; set; }
    public string ActorName { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string? EntityName { get; set; }
    public Guid? EmployeeId { get; set; }
    public string Summary { get; set; } = "";

    /// <summary>Daftar <c>AuditChange</c> dalam JSON.</summary>
    public string ChangesJson { get; set; } = "[]";

    /// <summary>Kapan aksinya terjadi di service asal (UTC).</summary>
    public DateTime OccurredAt { get; set; }

    /// <summary>Kapan catatan diterima service ini (UTC).</summary>
    public DateTime ReceivedAt { get; set; }
}

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AuditLog> Logs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AuditLog>(e =>
        {
            e.ToTable("AuditLogs");
            e.Property(x => x.MessageId).HasMaxLength(100).IsRequired();
            e.Property(x => x.Service).HasMaxLength(30).IsRequired();
            e.Property(x => x.Action).HasMaxLength(60).IsRequired();
            e.Property(x => x.ActorName).HasMaxLength(150).IsRequired();
            e.Property(x => x.EntityType).HasMaxLength(50).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(100).IsRequired();
            e.Property(x => x.EntityName).HasMaxLength(200);
            e.Property(x => x.Summary).HasMaxLength(500).IsRequired();
            e.Property(x => x.ChangesJson).IsRequired();
            e.HasIndex(x => x.MessageId).IsUnique();
            e.HasIndex(x => x.OccurredAt);
            e.HasIndex(x => new { x.EmployeeId, x.OccurredAt });
            e.HasIndex(x => new { x.ActorId, x.OccurredAt });
            e.HasIndex(x => new { x.EntityType, x.EntityId });
        });
    }

    /// <summary>Catatan audit hanya boleh ditambah: perubahan dan penghapusan ditolak.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnsureAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnsureAppendOnly()
    {
        if (ChangeTracker.Entries<AuditLog>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Catatan audit tidak boleh diubah atau dihapus.");
    }
}

/// <summary>Hanya dipakai `dotnet ef` saat membuat migration. Tidak membuka koneksi ke database.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=HRIS_Audit;Trusted_Connection=False")
            .Options);
}
