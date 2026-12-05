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
