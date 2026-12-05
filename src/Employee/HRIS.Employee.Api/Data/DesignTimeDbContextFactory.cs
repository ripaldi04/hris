using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HRIS.Employee.Api.Data;

/// <summary>Hanya dipakai `dotnet ef` saat membuat migration. Tidak membuka koneksi ke database.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=HRIS_Employee;Trusted_Connection=False")
            .Options);
}
