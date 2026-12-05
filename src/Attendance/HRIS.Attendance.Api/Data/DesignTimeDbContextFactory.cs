using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HRIS.Attendance.Api.Data;

/// <summary>Hanya dipakai `dotnet ef` saat membuat migration. Tidak membuka koneksi ke database.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=HRIS_Attendance;Trusted_Connection=False")
            .Options);
}
