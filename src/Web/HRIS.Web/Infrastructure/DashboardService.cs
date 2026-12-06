using System.Globalization;
using HRIS.Web.Models;

namespace HRIS.Web.Infrastructure;

/// <summary>
/// Mengumpulkan data dashboard dari beberapa API. Setiap bagian dimuat terpisah:
/// bila satu service sedang mati, bagian itu kosong dan bagian lain tetap tampil.
/// </summary>
public class DashboardService(
    EmployeeApiClient employees,
    AttendanceApiClient attendance,
    PayrollApiClient payroll,
    IConfiguration config,
    ILogger<DashboardService> logger)
{
    private static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");
    private const int TrendDays = 7;
    private const int MaxDepartments = 8;

    /// <summary>Tanggal hari ini menurut zona waktu kantor (sama dengan Attendance API).</summary>
    public DateOnly Today()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(config["Office:TimeZone"] ?? "Asia/Jakarta");
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
    }

    public async Task<ManagerDashboard> ManagerAsync(CancellationToken ct)
    {
        var today = Today();
        var d = new ManagerDashboard { Today = today };

        // Panggilan berurutan: token cukup diperbarui sekali di awal request.
        var statusCounts = await TryAsync("status karyawan", async () =>
        {
            var counts = new Dictionary<string, int>();
            foreach (var s in EmploymentStatuses.All)
            {
                counts[s] = (await employees.EmployeesAsync(null, null, s, 1, 1, ct)).TotalCount;
            }
            return counts;
        });
        if (statusCounts is not null)
        {
            d.TotalEmployees = statusCounts.Values.Sum();
            d.ActiveEmployees = statusCounts["Active"];
            Func<decimal, string> fmt = ChartFormat.People;
            string[] colors = [ChartColors.Series1, ChartColors.Series2, ChartColors.Series3, ChartColors.Series4];
            d.EmployeeStatus = new DonutModel(
                "Status kepegawaian", "Seluruh karyawan yang tercatat",
                EmploymentStatuses.All.Select((s, i) => new DonutSlice(EmploymentStatuses.Label(s), statusCounts[s], colors[i])).ToList(),
                "karyawan", fmt, "Belum ada data karyawan.");
        }

        var departments = await TryAsync("departemen", () => employees.DepartmentsAsync(ct: ct));
        if (departments is not null)
        {
            var sorted = departments.OrderByDescending(x => x.EmployeeCount).ThenBy(x => x.Name).ToList();
            var items = sorted.Take(MaxDepartments).Select(x => new BarItem(x.Name, x.EmployeeCount)).ToList();
            if (sorted.Count > MaxDepartments)
            {
                items.Add(new BarItem("Lainnya", sorted.Skip(MaxDepartments).Sum(x => x.EmployeeCount)));
            }
            d.Departments = new BarListModel(
                "Karyawan per departemen", "Jumlah karyawan di setiap departemen", items, ChartColors.Series1,
                ChartFormat.People, "Belum ada departemen.", "Departemen", "Karyawan");
        }

        var trend = await TryAsync("tren absensi", async () =>
        {
            var columns = new List<ColumnGroup>();
            foreach (var day in RecentWorkdays(today, TrendDays))
            {
                var records = await DailyAllAsync(day, ct);
                var late = records.Count(r => r.IsLate);
                columns.Add(new ColumnGroup(day.ToString("ddd d/M", Id), day.ToString("dddd, d MMMM yyyy", Id),
                    [records.Count - late, late]));
            }
            return columns;
        });
        if (trend is not null)
        {
            d.AttendanceTrend = new ColumnChartModel(
                "Kehadiran 7 hari kerja terakhir", "Jumlah karyawan yang absen masuk per hari",
                [new ChartSeries("Tepat waktu", ChartColors.Series1), new ChartSeries("Terlambat", ChartColors.Series2)],
                trend, ChartFormat.Number, "Belum ada data absensi pada 7 hari kerja terakhir.", "Tanggal",
                DetailFormat: ChartFormat.People);

            var todayLabel = today.ToString("dddd, d MMMM yyyy", Id);
            var todayColumn = trend.FirstOrDefault(c => c.FullLabel == todayLabel);
            if (todayColumn is not null)
            {
                d.PresentToday = (int)todayColumn.Values.Sum();
                d.LateToday = (int)todayColumn.Values[1];
            }
        }
        if (d.PresentToday is null)
        {
            var todayRecords = await TryAsync("absensi hari ini", () => DailyAllAsync(today, ct));
            d.PresentToday = todayRecords?.Count;
            d.LateToday = todayRecords?.Count(r => r.IsLate);
        }

        var leaveCounts = await TryAsync("status cuti", async () =>
        {
            var counts = new Dictionary<string, int>();
            foreach (var s in LeaveLabels.Statuses)
            {
                var page = await attendance.LeavesAsync(s, 1, ct, pageSize: s == "Pending" ? 5 : 1);
                counts[s] = page.TotalCount;
                if (s == "Pending") d.PendingList = page.Items;
            }
            return counts;
        });
        if (leaveCounts is not null)
        {
            d.PendingLeaves = leaveCounts["Pending"];
            string[] colors = [ChartColors.Series1, ChartColors.Series2, ChartColors.Series3, ChartColors.Series4];
            d.LeaveStatus = new DonutModel(
                "Pengajuan cuti", "Semua pengajuan menurut status",
                LeaveLabels.Statuses.Select((s, i) => new DonutSlice(LeaveLabels.Status(s), leaveCounts[s], colors[i])).ToList(),
                "pengajuan", v => $"{ChartFormat.Number(v)} pengajuan", "Belum ada pengajuan cuti.");
        }

        var runs = await TryAsync("penggajian", () => payroll.RunsAsync(ct));
        if (runs is not null)
        {
            var last = runs.OrderBy(r => r.Year).ThenBy(r => r.Month).TakeLast(6).ToList();
            d.PayrollTrend = new ColumnChartModel(
                "Total gaji bersih per periode", "6 periode penggajian terakhir (draf dan final)",
                [new ChartSeries("Gaji bersih", ChartColors.Series1)],
                last.Select(r =>
                {
                    var period = new DateOnly(r.Year, r.Month, 1);
                    return new ColumnGroup(period.ToString("MMM yy", Id),
                        $"{period.ToString("MMMM yyyy", Id)} · {PayrollLabels.Status(r.Status)} · {r.EmployeeCount} karyawan",
                        [r.TotalNet]);
                }).ToList(),
                ChartFormat.RupiahShort, "Belum ada proses penggajian.", "Periode",
                Integer: false, DetailFormat: ChartFormat.Rupiah);
        }

        return d;
    }

    public async Task<EmployeeDashboard?> EmployeeAsync(CancellationToken ct)
    {
        var me = await employees.MeAsync(ct);
        if (!me.Ok || me.Value is null) return null;

        var d = new EmployeeDashboard { Me = me.Value };
        d.Today = await TryAsync("absensi hari ini", () => attendance.TodayAsync(ct));
        var today = d.Today?.WorkDate ?? Today();
        d.MonthLabel = today.ToString("MMMM yyyy", Id);

        var month = await TryAsync("absensi bulan ini", () => attendance.MonthAsync(today.Year, today.Month, ct));
        if (month is not null)
        {
            d.PresentThisMonth = month.Count;
            d.LateMinutesThisMonth = month.Sum(r => r.LateMinutes);
            d.WorkHours = new ColumnChartModel(
                "Jam kerja " + d.MonthLabel, "Lama bekerja per hari, dihitung dari absen masuk sampai pulang",
                [new ChartSeries("Tepat waktu", ChartColors.Series1), new ChartSeries("Terlambat", ChartColors.Series2)],
                month.OrderBy(r => r.WorkDate).Select(r =>
                {
                    var hours = (decimal)Math.Round(r.WorkedHours ?? 0, 1);
                    var label = r.WorkDate.ToString("dddd, d MMMM", Id)
                        + (r.IsLate ? $" · terlambat {r.LateMinutes} menit" : "")
                        + (r.CheckOutAt is null ? " · belum absen pulang" : "");
                    return new ColumnGroup(r.WorkDate.Day.ToString(Id), label, r.IsLate ? [0m, hours] : [hours, 0m]);
                }).ToList(),
                ChartFormat.Hours, "Belum ada absensi pulang di bulan ini.", "Tanggal", Integer: false);
        }

        // BalanceAsync boleh mengembalikan null (belum ada jatah cuti); TryAsync tetap meneruskan null itu apa adanya.
        d.Balance = await TryAsync("saldo cuti", async () => (await attendance.BalanceAsync(ct))!);
        if (d.Balance is { } b)
        {
            d.Leave = new DonutModel(
                $"Jatah cuti tahunan {b.Year}", $"Kuota {b.AnnualQuota} hari kerja",
                [
                    new DonutSlice("Sisa", b.Remaining, ChartColors.Series1),
                    new DonutSlice("Terpakai", b.Used, ChartColors.Series2),
                    new DonutSlice("Menunggu persetujuan", b.Pending, ChartColors.Series3),
                ],
                "hari", v => $"{ChartFormat.Number(v)} hari", "Belum ada jatah cuti.");
        }

        var slips = await TryAsync("slip gaji", () => payroll.MyPayslipsAsync(ct));
        if (slips is not null)
        {
            var last = slips.OrderBy(s => s.Year).ThenBy(s => s.Month).TakeLast(6).ToList();
            d.NetPay = new ColumnChartModel(
                "Gaji bersih", "6 slip gaji terakhir",
                [new ChartSeries("Gaji bersih", ChartColors.Series1)],
                last.Select(s =>
                {
                    var period = new DateOnly(s.Year, s.Month, 1);
                    return new ColumnGroup(period.ToString("MMM yy", Id), period.ToString("MMMM yyyy", Id), [s.NetPay]);
                }).ToList(),
                ChartFormat.RupiahShort, "Belum ada slip gaji.", "Periode", Integer: false, DetailFormat: ChartFormat.Rupiah);
        }

        return d;
    }

    /// <summary>Hari kerja (Senin–Jumat) terakhir, dari yang paling lama sampai <paramref name="today"/>.</summary>
    public static List<DateOnly> RecentWorkdays(DateOnly today, int count)
    {
        var days = new List<DateOnly>();
        for (var day = today; days.Count < count; day = day.AddDays(-1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) days.Add(day);
        }
        days.Reverse();
        return days;
    }

    /// <summary>Semua absensi pada satu tanggal (API membatasi 50 baris per halaman).</summary>
    private async Task<List<AttendanceDto>> DailyAllAsync(DateOnly date, CancellationToken ct)
    {
        var all = new List<AttendanceDto>();
        for (var page = 1; page <= 20; page++)
        {
            var result = await attendance.DailyAsync(date, null, page, ct);
            all.AddRange(result.Items);
            if (page >= result.TotalPages) break;
        }
        return all;
    }

    /// <summary>
    /// Bagian dashboard yang gagal dimuat (service mati, akses ditolak) dikosongkan dan dicatat di log.
    /// Sesi login yang habis tetap dilempar supaya pengguna diarahkan ke halaman masuk.
    /// </summary>
    private async Task<T?> TryAsync<T>(string section, Func<Task<T>> load) where T : class
    {
        try
        {
            return await load();
        }
        catch (Exception ex) when (ex is HttpRequestException or ApiForbiddenException
                                   || (ex is TaskCanceledException tce && tce.InnerException is TimeoutException))
        {
            logger.LogWarning(ex, "Data dashboard bagian {Section} tidak bisa dimuat", section);
            return null;
        }
    }
}
