namespace HRIS.BuildingBlocks.Messaging;

/// <summary>
/// Kontrak event antar service. Routing key RabbitMQ = nama event.
/// Field hanya boleh ditambah, jangan diubah atau dihapus, supaya consumer lama tetap jalan.
/// </summary>
public static class EventNames
{
    public const string PayslipIssued = "payroll.payslip.issued";
    public const string LeaveReviewed = "attendance.leave.reviewed";
}

/// <summary>Slip gaji sudah final dan bisa dilihat karyawan.</summary>
public record PayslipIssued(
    Guid PayslipId,
    Guid EmployeeId,
    string EmployeeName,
    string Email,
    int Year,
    int Month,
    decimal NetPay);

/// <summary>Pengajuan cuti disetujui atau ditolak.</summary>
public record LeaveReviewed(
    Guid LeaveId,
    Guid EmployeeId,
    string EmployeeName,
    string Email,
    string Type,
    DateOnly StartDate,
    DateOnly EndDate,
    int WorkingDays,
    bool Approved,
    string ReviewedByName,
    string? Note);
