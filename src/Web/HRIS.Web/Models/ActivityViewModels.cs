using HRIS.Web.Infrastructure;

namespace HRIS.Web.Models;

/// <summary>Navigasi halaman yang mempertahankan filter di query string.</summary>
/// <param name="Noun">Nama barang yang dihitung, misalnya "aktivitas".</param>
public record PagerModel(int Page, int TotalPages, int TotalCount, string Noun);

/// <summary>Halaman log aktivitas Admin: tab perubahan data dan tab riwayat login.</summary>
public class ActivityViewModel
{
    public const string ChangesTab = "changes";
    public const string LoginsTab = "logins";

    public string Tab { get; init; } = ChangesTab;
    public string? Search { get; init; }

    /// <summary>Awalan kode aksi (misalnya "salary."), untuk tab perubahan data.</summary>
    public string? Group { get; init; }

    /// <summary>"failed" atau "success", untuk tab riwayat login.</summary>
    public string? Result { get; init; }

    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    public PagedResult<AuditLogDto>? Changes { get; init; }
    public PagedResult<LoginAttemptDto>? Logins { get; init; }

    /// <summary>Pesan bila data tidak bisa dimuat (misalnya service sedang mati).</summary>
    public string? Error { get; init; }

    public bool IsLogins => Tab == LoginsTab;
}
