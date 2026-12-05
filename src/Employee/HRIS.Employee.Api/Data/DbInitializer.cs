using HRIS.Employee.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Employee.Api.Data;

/// <summary>Menjalankan migration dan mengisi contoh departemen/jabatan bila tabel masih kosong.</summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync(ct);

        if (await db.Departments.AnyAsync(ct))
            return;

        Department Dept(string code, string name, params (string Code, string Name)[] positions) => new()
        {
            Code = code,
            Name = name,
            Positions = positions.Select(p => new Position { Code = p.Code, Name = p.Name }).ToList(),
        };

        db.Departments.AddRange(
            Dept("HR", "Human Resources", ("HR-MGR", "HR Manager"), ("HR-STF", "HR Staff")),
            Dept("IT", "Information Technology", ("IT-MGR", "IT Manager"), ("IT-DEV", "Software Developer"), ("IT-SUP", "IT Support")),
            Dept("FIN", "Finance", ("FIN-MGR", "Finance Manager"), ("FIN-ACC", "Accountant")));
        await db.SaveChangesAsync(ct);
    }
}
