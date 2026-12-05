using HRIS.Employee.Api.Contracts;
using HRIS.Employee.Api.Data;
using HRIS.Employee.Api.Domain;
using HRIS.Employee.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Employee.Tests;

public class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Service Employee di atas database in-memory, dengan satu departemen dan dua jabatan.</summary>
public sealed class TestContext : IDisposable
{
    public ManualClock Clock { get; } = new(new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero));
    public AppDbContext Db { get; }
    public OrganizationService Org { get; }
    public EmployeeService Employees { get; }

    public Department It { get; }
    public Position Developer { get; }
    public Position Support { get; }

    public TestContext()
    {
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        Org = new OrganizationService(Db);
        Employees = new EmployeeService(Db, Clock);

        It = new Department { Code = "IT", Name = "Information Technology" };
        Developer = new Position { Code = "IT-DEV", Name = "Developer", Department = It };
        Support = new Position { Code = "IT-SUP", Name = "Support", Department = It };
        Db.AddRange(It, Developer, Support);
        Db.SaveChanges();
    }

    public EmployeeRequest NewEmployee(string email = "budi@hris.test", Guid? userId = null) =>
        new("Budi Santoso", email, "0812", new DateOnly(2026, 1, 15), It.Id, Developer.Id, userId);

    public void Dispose() => Db.Dispose();
}
