using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace HRIS.Attendance.Api.Services;

public class AttendanceOptions
{
    public const string Section = "Attendance";

    /// <summary>Zona waktu kantor (IANA), misalnya Asia/Jakarta.</summary>
    [Required] public string TimeZone { get; set; } = "Asia/Jakarta";
    public TimeOnly WorkStart { get; set; } = new(8, 0);
    public TimeOnly WorkEnd { get; set; } = new(17, 0);
    [Range(0, 120)] public int LateGraceMinutes { get; set; } = 15;
    [Range(0, 60)] public int AnnualLeaveDays { get; set; } = 12;
}

/// <summary>Jam dan tanggal kerja menurut zona waktu kantor. Hari kerja: Senin–Jumat.</summary>
public class WorkCalendar(IOptions<AttendanceOptions> options, TimeProvider clock)
{
    private readonly AttendanceOptions _opt = options.Value;
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);

    public AttendanceOptions Options => _opt;

    public DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    public DateTime LocalNow => TimeZoneInfo.ConvertTimeFromUtc(UtcNow, _zone);

    public DateOnly Today => DateOnly.FromDateTime(LocalNow);

    public static bool IsWorkingDay(DateOnly date) =>
        date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    public static int WorkingDaysBetween(DateOnly start, DateOnly end)
    {
        var days = 0;
        for (var d = start; d <= end; d = d.AddDays(1))
            if (IsWorkingDay(d)) days++;
        return days;
    }

    /// <summary>Menit keterlambatan dari jam masuk + toleransi. 0 bila tepat waktu.</summary>
    public int LateMinutes(DateTime checkInUtc)
    {
        var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(checkInUtc, _zone));
        var limit = _opt.WorkStart.AddMinutes(_opt.LateGraceMinutes);
        return local > limit ? (int)(local - _opt.WorkStart).TotalMinutes : 0;
    }
}
