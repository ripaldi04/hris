using HRIS.Attendance.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRIS.Attendance.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AttendanceRecord> Attendance => Set<AttendanceRecord>();
    public DbSet<LeaveRequest> Leaves => Set<LeaveRequest>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AttendanceRecord>(e =>
        {
            e.ToTable("AttendanceRecords");
            e.OwnsOne(x => x.Employee, MapEmployee);
            e.HasIndex(x => new { x.UserId, x.WorkDate }).IsUnique();
            e.HasIndex(x => x.WorkDate);
        });

        b.Entity<LeaveRequest>(e =>
        {
            e.ToTable("LeaveRequests");
            e.OwnsOne(x => x.Employee, MapEmployee);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            e.Property(x => x.ReviewedByName).HasMaxLength(150);
            e.Property(x => x.ReviewNote).HasMaxLength(500);
            e.HasIndex(x => new { x.UserId, x.StartDate });
            e.HasIndex(x => x.Status);
        });
    }

    private static void MapEmployee<T>(OwnedNavigationBuilder<T, EmployeeSnapshot> o) where T : class
    {
        o.Property(x => x.EmployeeId).HasColumnName("EmployeeId");
        o.Property(x => x.EmployeeNumber).HasColumnName("EmployeeNumber").HasMaxLength(20);
        o.Property(x => x.EmployeeName).HasColumnName("EmployeeName").HasMaxLength(150);
        o.Property(x => x.DepartmentId).HasColumnName("DepartmentId");
        o.Property(x => x.DepartmentName).HasColumnName("DepartmentName").HasMaxLength(100);
    }
}
