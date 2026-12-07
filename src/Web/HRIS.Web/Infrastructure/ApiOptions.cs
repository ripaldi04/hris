namespace HRIS.Web.Infrastructure;

/// <summary>Alamat service backend. Di Docker memakai nama container, di lokal memakai localhost.</summary>
public class ApiOptions
{
    public const string Section = "Services";

    public string IdentityApi { get; set; } = "http://localhost:5101";
    public string EmployeeApi { get; set; } = "http://localhost:5103";
    public string AttendanceApi { get; set; } = "http://localhost:5105";
    public string PayrollApi { get; set; } = "http://localhost:5107";
    public string AuditApi { get; set; } = "http://localhost:5111";
}

/// <summary>Tampilan tanggal dan jam dalam Bahasa Indonesia dan zona waktu kantor (WIB).</summary>
public static class Display
{
    private static readonly System.Globalization.CultureInfo Id = new("id-ID");
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Jakarta");

    public static string Date(DateOnly d) => d.ToString("dddd, d MMMM yyyy", Id);
    public static string ShortDate(DateOnly d) => d.ToString("d MMM yyyy", Id);
    public static string Time(DateTime? utc) =>
        utc is null ? "-" : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc), Zone).ToString("HH:mm");
    public static string Stamp(DateTime? utc) =>
        utc is null ? "-" : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc), Zone).ToString("d MMM yyyy HH:mm", Id);
    public static string Money(decimal value) => "Rp " + value.ToString("N0", Id);
    /// <summary>Angka dengan titik pemisah ribuan (6.000.000), untuk isian rupiah.</summary>
    public static string Number(decimal? value) => value?.ToString("N0", Id) ?? string.Empty;
    public static string Period(int year, int month) => new DateTime(year, month, 1).ToString("MMMM yyyy", Id);
}

public static class AppRoles
{
    public const string Admin = "Admin";
    public const string HR = "HR";
    public const string Employee = "Employee";
    public const string AdminOrHR = $"{Admin},{HR}";
}
