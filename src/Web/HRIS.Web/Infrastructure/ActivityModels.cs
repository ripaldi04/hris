namespace HRIS.Web.Infrastructure;

/// <summary>Satu percobaan login dari Identity API.</summary>
public record LoginAttemptDto(
    Guid Id,
    Guid? UserId,
    string Email,
    string? FullName,
    bool Succeeded,
    string? FailureReason,
    bool UsedMfa,
    string? IpAddress,
    string? UserAgent,
    DateTime OccurredAt)
{
    public string ResultLabel => Succeeded
        ? UsedMfa ? "Berhasil (dengan MFA)" : "Berhasil"
        : FailureReason switch
        {
            "unknown-account" => "Email tidak terdaftar",
            "wrong-password" => "Password salah",
            "not-activated" => "Akun belum diaktifkan",
            "inactive" => "Akun nonaktif",
            "mfa-failed" => "Kode MFA salah",
            "mfa-locked" => "MFA terkunci",
            _ => "Gagal",
        };

    public string Device => UserAgents.Describe(UserAgent);
}

public record AuditChangeDto(string Field, string? Before, string? After);

/// <summary>Satu catatan log aktivitas dari Audit API.</summary>
public record AuditLogDto(
    Guid Id,
    string Service,
    string Action,
    Guid? ActorId,
    string ActorName,
    string EntityType,
    string EntityId,
    string? EntityName,
    Guid? EmployeeId,
    string Summary,
    List<AuditChangeDto> Changes,
    DateTime OccurredAt)
{
    public string ActionLabel => AuditLabels.Action(Action);
    public string ServiceLabel => AuditLabels.Service(Service);
}

/// <summary>Label Bahasa Indonesia untuk kode aksi dan service di log aktivitas.</summary>
public static class AuditLabels
{
    public static readonly IReadOnlyList<(string Value, string Label)> ActionGroups =
    [
        ("employee.", "Data karyawan"),
        ("department.", "Departemen"),
        ("position.", "Jabatan"),
        ("salary.", "Gaji"),
        ("payroll.", "Penggajian"),
        ("leave.", "Cuti"),
        ("user.", "Akun dan keamanan"),
    ];

    public static string Action(string code) => code switch
    {
        "employee.created" => "Karyawan ditambah",
        "employee.updated" => "Data karyawan diubah",
        "employee.status-changed" => "Status karyawan diubah",
        "department.created" => "Departemen ditambah",
        "department.updated" => "Departemen diubah",
        "department.deleted" => "Departemen dihapus",
        "position.created" => "Jabatan ditambah",
        "position.updated" => "Jabatan diubah",
        "position.deleted" => "Jabatan dihapus",
        "salary.updated" => "Gaji diubah",
        "payroll.run-calculated" => "Gaji dihitung",
        "payroll.run-finalized" => "Penggajian difinalkan",
        "leave.reviewed" => "Cuti ditinjau",
        "user.invited" => "Undangan akun",
        "user.created" => "Akun dibuat",
        "user.roles-changed" => "Peran diubah",
        "user.activated" => "Akun diaktifkan",
        "user.deactivated" => "Akun dinonaktifkan",
        "user.mfa-reset" => "MFA direset",
        "user.password-set" => "Password dibuat",
        "user.mfa-enabled" => "MFA diaktifkan",
        "user.mfa-disabled" => "MFA dinonaktifkan",
        _ => code,
    };

    public static string Service(string code) => code switch
    {
        "identity" => "Akun",
        "employee" => "Karyawan",
        "attendance" => "Kehadiran",
        "payroll" => "Penggajian",
        _ => code,
    };

    /// <summary>Warna badge per kelompok aksi.</summary>
    public static string Tone(string code) => code switch
    {
        _ when code.EndsWith(".deleted") || code == "user.deactivated" || code == "user.mfa-disabled" || code == "user.mfa-reset" => "danger",
        _ when code.EndsWith(".created") || code == "user.activated" || code == "user.mfa-enabled" || code == "user.invited" => "success",
        _ when code.StartsWith("salary.") || code.StartsWith("payroll.") => "warning",
        _ => "primary",
    };
}

/// <summary>Ringkasan browser dan sistem operasi dari User-Agent, misalnya "Chrome di Windows".</summary>
public static class UserAgents
{
    public static string Describe(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua)) return "Tidak diketahui";

        var browser =
            ua.Contains("Edg/") ? "Edge" :
            ua.Contains("OPR/") || ua.Contains("Opera") ? "Opera" :
            ua.Contains("Firefox/") ? "Firefox" :
            ua.Contains("Chrome/") || ua.Contains("CriOS/") ? "Chrome" :
            ua.Contains("Safari/") ? "Safari" :
            ua.Contains("curl/") ? "curl" :
            ua.Contains("PowerShell") ? "PowerShell" :
            null;

        var os =
            ua.Contains("Windows") ? "Windows" :
            ua.Contains("Android") ? "Android" :
            ua.Contains("iPhone") || ua.Contains("iPad") ? "iOS" :
            ua.Contains("Mac OS X") ? "macOS" :
            ua.Contains("Linux") ? "Linux" :
            null;

        return (browser, os) switch
        {
            (not null, not null) => $"{browser} di {os}",
            (not null, null) => browser,
            (null, not null) => os,
            _ => ua.Length <= 40 ? ua : ua[..40] + "…",
        };
    }
}
