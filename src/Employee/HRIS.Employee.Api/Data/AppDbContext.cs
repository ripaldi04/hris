using HRIS.BuildingBlocks.Messaging;
using HRIS.Employee.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Employee.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IHasOutbox
{
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Position> Positions => Set<Position>();
    public DbSet<Domain.Employee> Employees => Set<Domain.Employee>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.AddOutbox();

        b.Entity<Department>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
        });

        b.Entity<Position>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasOne(x => x.Department).WithMany(d => d.Positions)
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Domain.Employee>(e =>
        {
            e.Property(x => x.EmployeeNumber).HasMaxLength(20).IsRequired();
            e.HasIndex(x => x.EmployeeNumber).IsUnique();
            e.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.Status); // filter status di daftar karyawan
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("[UserId] IS NOT NULL");

            e.HasOne(x => x.Department).WithMany(d => d.Employees)
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Position).WithMany(p => p.Employees)
                .HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
