namespace HRIS.Attendance.Api.Domain;

/// <summary>
/// Data karyawan yang disalin dari Employee service saat absen atau mengajukan cuti,
/// supaya rekap tetap bisa menampilkan nama tanpa memanggil service lain.
/// </summary>
public class EmployeeSnapshot
{
    public Guid EmployeeId { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public int DepartmentId { get; set; }
    public string DepartmentName { get; set; } = string.Empty;
}

public class AttendanceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Id akun di Identity service (claim `sub`).</summary>
    public Guid UserId { get; set; }
    public EmployeeSnapshot Employee { get; set; } = new();

    /// <summary>Tanggal kerja menurut zona waktu kantor.</summary>
    public DateOnly WorkDate { get; set; }
    public DateTime CheckInAt { get; set; }
    public DateTime? CheckOutAt { get; set; }
    public bool IsLate { get; set; }
    public int LateMinutes { get; set; }
}

public enum LeaveType
{
    Annual = 1,
    Sick = 2,
    Unpaid = 3,
}

public enum LeaveStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Cancelled = 4,
}

public class LeaveRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public EmployeeSnapshot Employee { get; set; } = new();

    /// <summary>Email karyawan saat mengajukan, untuk notifikasi hasil peninjauan.</summary>
    public string? EmployeeEmail { get; set; }

    public LeaveType Type { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    /// <summary>Jumlah hari kerja (Seninâ€“Jumat) dalam rentang tanggal.</summary>
    public int WorkingDays { get; set; }
    public string Reason { get; set; } = string.Empty;

    public LeaveStatus Status { get; set; } = LeaveStatus.Pending;
    public Guid? ReviewedByUserId { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }

    public DateTime CreatedAt { get; set; }
}
