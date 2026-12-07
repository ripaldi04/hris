using System.Globalization;
using System.Text.Encodings.Web;
using HRIS.BuildingBlocks.Messaging;

namespace HRIS.Notification.Api.Services;

/// <summary>Isi email untuk setiap event. Semua nilai dari event di-encode supaya aman di HTML.</summary>
public class EmailTemplates(string webBaseUrl)
{
    private static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");
    private static readonly HtmlEncoder Html = HtmlEncoder.Default;

    private readonly string _web = webBaseUrl.TrimEnd('/');

    public static string Money(decimal value) => "Rp " + value.ToString("N0", Id);

    public static string Period(int year, int month) => new DateTime(year, month, 1).ToString("MMMM yyyy", Id);

    private static string Date(DateOnly d) => d.ToString("d MMMM yyyy", Id);

    public EmailMessage PayslipIssued(PayslipIssued e)
    {
        var period = Period(e.Year, e.Month);
        var body = $"""
            <p>Halo {Html.Encode(e.EmployeeName)},</p>
            <p>Slip gaji periode <strong>{Html.Encode(period)}</strong> sudah tersedia.</p>
            <p>Gaji bersih: <strong>{Html.Encode(Money(e.NetPay))}</strong></p>
            <p><a href="{_web}/Payslips/Details/{e.PayslipId}">Lihat slip gaji</a></p>
            """;
        return new EmailMessage(e.Email, e.EmployeeName, $"Slip gaji {period}", Layout(body));
    }

    public EmailMessage LeaveReviewed(LeaveReviewed e)
    {
        var result = e.Approved ? "disetujui" : "ditolak";
        var range = e.StartDate == e.EndDate ? Date(e.StartDate) : $"{Date(e.StartDate)} – {Date(e.EndDate)}";
        var note = string.IsNullOrWhiteSpace(e.Note) ? "" : $"<p>Catatan: “{Html.Encode(e.Note)}”</p>";
        var body = $"""
            <p>Halo {Html.Encode(e.EmployeeName)},</p>
            <p>Pengajuan {Html.Encode(LeaveType(e.Type))} tanggal <strong>{Html.Encode(range)}</strong>
            ({e.WorkingDays} hari kerja) <strong>{result}</strong> oleh {Html.Encode(e.ReviewedByName)}.</p>
            {note}
            <p><a href="{_web}/Leaves">Lihat riwayat cuti</a></p>
            """;
        return new EmailMessage(e.Email, e.EmployeeName, $"Pengajuan cuti {result}", Layout(body));
    }

    /// <summary>Undangan akun: tautan untuk membuat password pertama. Token sudah aman untuk URL (Base64Url).</summary>
    public EmailMessage UserInvited(UserInvited e)
    {
        var link = $"{_web}/Account/SetPassword?token={Uri.EscapeDataString(e.Token)}";
        var body = $"""
            <p>Halo {Html.Encode(e.FullName)},</p>
            <p>{Html.Encode(e.InvitedByName)} mengundang Anda untuk memakai HRIS: absen, mengajukan cuti, dan melihat slip gaji.</p>
            <p>Login dengan email <strong>{Html.Encode(e.Email)}</strong>. Buat password Anda lewat tombol berikut:</p>
            {Button(link, "Buat password")}
            <p style="color:#6c757d;font-size:13px">Tautan berlaku sampai {Html.Encode(Stamp(e.ExpiresAt))} WIB dan hanya bisa dipakai sekali.
            Bila tidak merasa bekerja di perusahaan ini, abaikan email ini.</p>
            """;
        return new EmailMessage(e.Email, e.FullName, "Undangan akun HRIS", Layout(body));
    }

    public EmailMessage PasswordResetRequested(PasswordResetRequested e)
    {
        var link = $"{_web}/Account/SetPassword?token={Uri.EscapeDataString(e.Token)}";
        var body = $"""
            <p>Halo {Html.Encode(e.FullName)},</p>
            <p>Ada permintaan untuk mengganti password akun HRIS Anda ({Html.Encode(e.Email)}).</p>
            {Button(link, "Buat password baru")}
            <p style="color:#6c757d;font-size:13px">Tautan berlaku sampai {Html.Encode(Stamp(e.ExpiresAt))} WIB dan hanya bisa dipakai sekali.
            Bila Anda tidak memintanya, abaikan email ini; password Anda tidak berubah.</p>
            """;
        return new EmailMessage(e.Email, e.FullName, "Reset password HRIS", Layout(body));
    }

    private static string Button(string href, string text) =>
        $"""<p><a href="{Html.Encode(href)}" style="display:inline-block;background:#1b6fd6;color:#fff;text-decoration:none;padding:10px 18px;border-radius:6px;font-weight:600">{Html.Encode(text)}</a></p><p style="font-size:13px;color:#6c757d">Bila tombol tidak bisa diklik, salin alamat ini ke browser:<br>{Html.Encode(href)}</p>""";

    // Waktu kedaluwarsa ditampilkan dalam WIB (UTC+7, tanpa perubahan musim).
    private static string Stamp(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).AddHours(7).ToString("d MMMM yyyy HH:mm", Id);

    private static string LeaveType(string type) => type switch
    {
        "Annual" => "cuti tahunan",
        "Sick" => "cuti sakit",
        "Unpaid" => "cuti di luar tanggungan",
        _ => "cuti",
    };

    private static string Layout(string body) => $"""
        <!DOCTYPE html>
        <html lang="id"><body style="font-family:Segoe UI,Arial,sans-serif;font-size:15px;color:#212529;line-height:1.5">
        {body}
        <p style="color:#6c757d;font-size:13px">Email ini dikirim otomatis oleh HRIS. Jangan dibalas.</p>
        </body></html>
        """;
}
