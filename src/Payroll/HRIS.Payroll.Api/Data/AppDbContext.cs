using HRIS.BuildingBlocks.Messaging;
using HRIS.Payroll.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Payroll.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IHasOutbox
{
    public DbSet<SalaryProfile> Salaries => Set<SalaryProfile>();
    public DbSet<PayrollRun> Runs => Set<PayrollRun>();
    public DbSet<Payslip> Payslips => Set<Payslip>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        // Rupiah: 18 digit, 2 desimal.
        c.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<SalaryProfile>(e =>
        {
            e.ToTable("SalaryProfiles");
            e.HasKey(x => x.EmployeeId);
            e.Property(x => x.EmployeeNumber).HasMaxLength(20);
            e.Property(x => x.EmployeeName).HasMaxLength(150);
            e.Property(x => x.UpdatedByName).HasMaxLength(150);
        });

        b.Entity<PayrollRun>(e =>
        {
            e.ToTable("PayrollRuns");
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CreatedByName).HasMaxLength(150);
            e.Property(x => x.FinalizedByName).HasMaxLength(150);
            e.HasIndex(x => new { x.Year, x.Month }).IsUnique();
            e.HasMany(x => x.Payslips).WithOne(x => x.Run).HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Payslip>(e =>
        {
            e.ToTable("Payslips");
            e.Property(x => x.EmployeeNumber).HasMaxLength(20);
            e.Property(x => x.EmployeeName).HasMaxLength(150);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.DepartmentName).HasMaxLength(100);
            e.Property(x => x.PositionName).HasMaxLength(100);
            e.HasIndex(x => new { x.RunId, x.EmployeeId }).IsUnique();
            e.HasIndex(x => x.UserId);
        });

        b.AddOutbox();
    }
}
