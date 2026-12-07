namespace HRIS.BuildingBlocks.Messaging;

/// <summary>
/// Kontrak event antar service. Routing key RabbitMQ = nama event.
/// Field hanya boleh ditambah, jangan diubah atau dihapus, supaya consumer lama tetap jalan.
/// </summary>
public static class EventNames
{
    public const string PayslipIssued = "payroll.payslip.issued";
    public const string LeaveReviewed = "attendance.leave.reviewed";
    public const string UserInvited = "identity.user.invited";
    public const string PasswordResetRequested = "identity.password.reset-requested";

    /// <summary>Catatan audit dari semua service (lihat HRIS.BuildingBlocks.Audit).</summary>
    public const string AuditRecorded = "audit.recorded";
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

/// <summary>
/// Akun baru dibuat lewat undangan. <paramref name="Token"/> adalah token sekali pakai untuk tautan aktivasi;
/// Identity hanya menyimpan hash-nya, dan token tidak berlaku lagi setelah dipakai atau kedaluwarsa.
/// </summary>
public record UserInvited(
    Guid UserId,
    string Email,
    string FullName,
    string Token,
    DateTime ExpiresAt,
    string InvitedByName);

/// <summary>Permintaan lupa password. <paramref name="Token"/> sekali pakai, berlaku singkat.</summary>
public record PasswordResetRequested(
    Guid UserId,
    string Email,
    string FullName,
    string Token,
    DateTime ExpiresAt);
