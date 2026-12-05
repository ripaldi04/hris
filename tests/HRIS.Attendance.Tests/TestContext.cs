using HRIS.Attendance.Api.Contracts;
using HRIS.Attendance.Api.Data;
using HRIS.Attendance.Api.Domain;
using HRIS.Attendance.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HRIS.Attendance.Tests;

public class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;

    /// <summary>Set jam menurut waktu Jakarta (UTC+7).</summary>
    public void SetJakarta(int year, int month, int day, int hour, int minute = 0) =>
        Now = new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.FromHours(7)).ToUniversalTime();
}

public class FakeDirectory : IEmployeeDirectory
{
    public EmployeeInfo? Current { get; set; } =
        new(Guid.NewGuid(), "EMP-00001", "Budi", 2, "Information Technology", "Active");

    public Task<EmployeeInfo?> GetCurrentAsync(CancellationToken ct = default) => Task.FromResult(Current);
}

/// <summary>
/// Service Attendance di atas database in-memory.
/// Jam awal: Senin 1 Juni 2026 07:50 WIB.
/// </summary>
public sealed class TestContext : IDisposable
{
    public static readonly Guid Budi = Guid.NewGuid();
    public static readonly Guid Hr = Guid.NewGuid();

    public ManualClock Clock { get; } = new(DateTimeOffset.MinValue);
    public FakeDirectory Directory { get; } = new();
    public AppDbContext Db { get; }
    public WorkCalendar Calendar { get; }
    public AttendanceService Attendance { get; }
    public LeaveService Leaves { get; }

    public TestContext()
    {
        Clock.SetJakarta(2026, 6, 1, 7, 50);
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        Calendar = new WorkCalendar(Options.Create(new AttendanceOptions()), Clock);
        Attendance = new AttendanceService(Db, Calendar, Directory);
        Leaves = new LeaveService(Db, Calendar, Directory);
    }

    public static LeaveCreateRequest Annual(string start, string end) =>
        new(LeaveType.Annual, DateOnly.Parse(start), DateOnly.Parse(end), "Liburan keluarga");

    public void Dispose() => Db.Dispose();
}
