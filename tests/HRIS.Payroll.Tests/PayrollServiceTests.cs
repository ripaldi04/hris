using HRIS.BuildingBlocks.Messaging;
using HRIS.Payroll.Api.Contracts;
using HRIS.Payroll.Api.Data;
using HRIS.Payroll.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HRIS.Payroll.Tests;

public class ManualClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

public class FakeEmployees : IEmployeeClient
{
    public List<EmployeeInfo> All { get; } = [];
    public bool Down { get; set; }

    public Task<EmployeeInfo?> GetAsync(Guid id, CancellationToken ct = default) =>
        Down ? throw new HttpRequestException("down") : Task.FromResult(All.SingleOrDefault(e => e.Id == id));

    public Task<IReadOnlyList<EmployeeInfo>> ListAllAsync(CancellationToken ct = default) =>
        Down ? throw new HttpRequestException("down") : Task.FromResult<IReadOnlyList<EmployeeInfo>>(All);
}

public class FakeAttendance : IAttendanceClient
{
    public List<AttendanceSummary> Rows { get; } = [];

    public Task<IReadOnlyList<AttendanceSummary>> MonthSummaryAsync(int year, int month, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AttendanceSummary>>(Rows);
}

/// <summary>Service Payroll di atas database in-memory. Hari ini: 15 Juni 2026.</summary>
public sealed class PayrollServiceTests : IDisposable
{
    private static readonly Guid BudiUser = Guid.NewGuid();
    private readonly EmployeeInfo _budi = new(Guid.NewGuid(), "EMP-00001", "Budi", "budi@hris.local", "Active", "IT", "Developer", BudiUser);
    private readonly EmployeeInfo _sari = new(Guid.NewGuid(), "EMP-00002", "Sari", "sari@hris.local", "OnLeave", "HR", "Staf HR", null);
    private readonly EmployeeInfo _tono = new(Guid.NewGuid(), "EMP-00003", "Tono", "tono@hris.local", "Active", "FIN", "Akuntan", null);
    private readonly EmployeeInfo _lama = new(Guid.NewGuid(), "EMP-00004", "Lama", "lama@hris.local", "Resigned", "IT", "Developer", null);

    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly FakeEmployees _employees = new();
    private readonly FakeAttendance _attendance = new();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 6, 15, 3, 0, 0, TimeSpan.Zero));
    private readonly SalaryService _salaries;
    private readonly PayrollService _payroll;

    public PayrollServiceTests()
    {
        var options = new PayrollOptions();
        _salaries = new SalaryService(_db, _employees, _clock, NullLogger<SalaryService>.Instance);
        _payroll = new PayrollService(_db, _employees, _attendance, new PayrollCalculator(options),
            Options.Create(options), _clock, NullLogger<PayrollService>.Instance);
        _employees.All.AddRange([_budi, _sari, _tono, _lama]);
    }

    public void Dispose() => _db.Dispose();

    private async Task SetSalary(EmployeeInfo e, decimal baseSalary, decimal meal = 0) =>
        Assert.Equal(ResultKind.Ok, (await _salaries.UpsertAsync(e.Id, new SalaryRequest(baseSalary, 0, meal), "HR")).Kind);

    [Fact]
    public async Task Gaji_karyawan_yang_belum_terdaftar_ditolak()
    {
        var r = await _salaries.UpsertAsync(Guid.NewGuid(), new SalaryRequest(5_000_000, 0, 0), "HR");
        Assert.Equal(ResultKind.NotFound, r.Kind);
    }

    [Fact]
    public async Task Menghitung_gaji_karyawan_aktif_dan_cuti_yang_punya_data_gaji()
    {
        await SetSalary(_budi, 5_000_000, meal: 50_000);
        await SetSalary(_sari, 6_000_000);
        await SetSalary(_lama, 9_000_000);
        _attendance.Rows.Add(new AttendanceSummary(_budi.Id, 10, 0, 0));

        var r = await _payroll.CreateRunAsync(2026, 6, "HR");

        Assert.Equal(ResultKind.Ok, r.Kind);
        var run = r.Value!;
        Assert.Equal("Draft", run.Run.Status);
        Assert.Equal(22, run.Run.WorkingDays);
        Assert.Equal(["EMP-00001", "EMP-00002"], run.Payslips.Select(p => p.EmployeeNumber));
        Assert.Equal(["EMP-00003 Tono"], run.Skipped); // aktif tapi gaji belum diisi; yang resign tidak digaji
        Assert.Equal(500_000, run.Payslips[0].MealAllowance);
        Assert.Equal(run.Payslips.Sum(p => p.NetPay), run.Run.TotalNet);
    }

    [Fact]
    public async Task Periode_yang_belum_dimulai_ditolak()
    {
        await SetSalary(_budi, 5_000_000);
        Assert.Equal(ResultKind.Invalid, (await _payroll.CreateRunAsync(2026, 7, "HR")).Kind);
    }

    [Fact]
    public async Task Tanpa_data_gaji_penggajian_ditolak()
    {
        Assert.Equal(ResultKind.Invalid, (await _payroll.CreateRunAsync(2026, 6, "HR")).Kind);
    }

    [Fact]
    public async Task Draft_bisa_dihitung_ulang_dengan_gaji_terbaru()
    {
        await SetSalary(_budi, 5_000_000);
        var first = (await _payroll.CreateRunAsync(2026, 6, "HR")).Value!;

        await SetSalary(_budi, 7_000_000);
        var again = await _payroll.CreateRunAsync(2026, 6, "HR");
        Assert.True(again.Kind == ResultKind.Ok, again.Error);
        var second = again.Value!;

        Assert.Equal(first.Run.Id, second.Run.Id);
        Assert.Single(second.Payslips);
        Assert.Equal(7_000_000, second.Payslips[0].BaseSalary);
        Assert.Equal(1, await _db.Payslips.CountAsync());
    }

    [Fact]
    public async Task Finalisasi_mengunci_periode_dan_menulis_event_ke_outbox()
    {
        await SetSalary(_budi, 5_000_000);
        await SetSalary(_sari, 6_000_000);
        var run = (await _payroll.CreateRunAsync(2026, 6, "HR")).Value!;
        Assert.Empty(_db.Outbox.Where(m => m.Type == EventNames.PayslipIssued));

        var final = await _payroll.FinalizeAsync(run.Run.Id, "Admin");

        Assert.Equal(ResultKind.Ok, final.Kind);
        Assert.Equal("Finalized", final.Value!.Run.Status);
        var events = await _db.Outbox.Where(m => m.Type == EventNames.PayslipIssued).ToListAsync();
        Assert.Equal(2, events.Count);
        // Gaji diatur dua kali, periode dihitung, lalu difinalisasi: semuanya tercatat di audit.
        var audits = await _db.Outbox.Where(m => m.Type == EventNames.AuditRecorded).Select(m => m.Payload).ToListAsync();
        Assert.Equal(4, audits.Count);
        Assert.Contains(audits, p => p.Contains("\"payroll.run-finalized\""));
        Assert.Contains("budi@hris.local", events.Select(e => e.Payload).Single(p => p.Contains("Budi")));

        Assert.Equal(ResultKind.Conflict, (await _payroll.FinalizeAsync(run.Run.Id, "Admin")).Kind);
        Assert.Equal(ResultKind.Conflict, (await _payroll.CreateRunAsync(2026, 6, "HR")).Kind);
    }

    [Fact]
    public async Task Karyawan_hanya_melihat_slip_final_miliknya()
    {
        await SetSalary(_budi, 5_000_000);
        await SetSalary(_sari, 6_000_000);
        var run = (await _payroll.CreateRunAsync(2026, 6, "HR")).Value!;
        var budiSlip = run.Payslips.Single(p => p.EmployeeName == "Budi").Id;
        var sariSlip = run.Payslips.Single(p => p.EmployeeName == "Sari").Id;

        Assert.Empty(await _payroll.MineAsync(BudiUser));
        Assert.Null(await _payroll.GetPayslipAsync(budiSlip, BudiUser, isAdminOrHr: false));
        Assert.NotNull(await _payroll.GetPayslipAsync(budiSlip, Guid.NewGuid(), isAdminOrHr: true));

        await _payroll.FinalizeAsync(run.Run.Id, "Admin");

        var mine = Assert.Single(await _payroll.MineAsync(BudiUser));
        Assert.Equal("Finalized", mine.Status);
        Assert.NotNull(await _payroll.GetPayslipAsync(budiSlip, BudiUser, isAdminOrHr: false));
        Assert.Null(await _payroll.GetPayslipAsync(sariSlip, BudiUser, isAdminOrHr: false));
    }

    [Fact]
    public async Task Service_lain_mati_menghasilkan_unavailable()
    {
        await SetSalary(_budi, 5_000_000);
        _employees.Down = true;

        Assert.Equal(ResultKind.Unavailable, (await _payroll.CreateRunAsync(2026, 6, "HR")).Kind);
        Assert.Equal(ResultKind.Unavailable, (await _salaries.UpsertAsync(_budi.Id, new SalaryRequest(1, 0, 0), "HR")).Kind);
    }
}
