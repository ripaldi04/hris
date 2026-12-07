using HRIS.BuildingBlocks.Messaging;
using HRIS.Identity.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Identity.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IHasOutbox
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<MfaRecoveryCode> RecoveryCodes => Set<MfaRecoveryCode>();
    public DbSet<AccountToken> AccountTokens => Set<AccountToken>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            // Kosong untuk akun undangan yang belum membuat password.
            e.Property(x => x.PasswordHash).IsRequired();
            e.Property(x => x.MfaSecret).HasMaxLength(500);
            e.Property(x => x.MfaPendingSecret).HasMaxLength(500);
        });

        b.Entity<MfaRecoveryCode>(e =>
        {
            e.ToTable("MfaRecoveryCodes");
            e.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
            e.HasIndex(x => new { x.UserId, x.CodeHash }).IsUnique();
            e.HasOne(x => x.User).WithMany(u => u.RecoveryCodes).HasForeignKey(x => x.UserId);
        });

        b.Entity<AccountToken>(e =>
        {
            e.ToTable("AccountTokens");
            e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.Purpose, x.UsedAt });
            e.HasOne(x => x.User).WithMany(u => u.AccountTokens).HasForeignKey(x => x.UserId);
        });

        b.Entity<LoginAttempt>(e =>
        {
            e.ToTable("LoginAttempts");
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.FailureReason).HasMaxLength(32);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(512);
            e.HasIndex(x => x.OccurredAt);
            e.HasIndex(x => new { x.UserId, x.OccurredAt });
            // Riwayat tetap ada walau akunnya nanti dihapus.
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.AddOutbox();

        b.Entity<Role>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.HasData(
                new Role { Id = 1, Name = Domain.Roles.Admin },
                new Role { Id = 2, Name = Domain.Roles.HR },
                new Role { Id = 3, Name = Domain.Roles.Employee });
        });

        b.Entity<UserRole>(e =>
        {
            e.HasKey(x => new { x.UserId, x.RoleId });
            e.HasOne(x => x.User).WithMany(u => u.UserRoles).HasForeignKey(x => x.UserId);
            e.HasOne(x => x.Role).WithMany(r => r.UserRoles).HasForeignKey(x => x.RoleId);
        });

        b.Entity<RefreshToken>(e =>
        {
            e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.Property(x => x.ReplacedByTokenHash).HasMaxLength(64);
            e.HasOne(x => x.User).WithMany(u => u.RefreshTokens).HasForeignKey(x => x.UserId);
        });
    }
}
