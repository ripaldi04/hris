using System.Net;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Data;
using HRIS.Identity.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Identity.Api.Services;

/// <summary>Alamat IP dan browser yang dipakai saat login.</summary>
public record LoginClient(string? IpAddress, string? UserAgent)
{
    /// <summary>
    /// Diisi Web MVC saat meneruskan login dari browser, karena Web memanggil API ini langsung di jaringan internal.
    /// Gateway menghapus header ini dari request luar supaya tidak bisa dipalsukan.
    /// </summary>
    public const string IpHeader = "X-Client-IP";
    public const string UserAgentHeader = "X-Client-User-Agent";

    public static readonly LoginClient Unknown = new(null, null);

    public static LoginClient From(HttpContext? http)
    {
        if (http is null) return Unknown;
        var headers = http.Request.Headers;

        var ip = ValidIp(headers[IpHeader].ToString())
            ?? ValidIp(headers["X-Real-IP"].ToString()) // dipasang gateway untuk request langsung ke API
            ?? http.Connection.RemoteIpAddress?.ToString();

        var agent = headers[UserAgentHeader].ToString();
        if (string.IsNullOrWhiteSpace(agent)) agent = headers.UserAgent.ToString();

        return new LoginClient(ip, Cut(agent, 512));
    }

    private static string? ValidIp(string value) =>
        IPAddress.TryParse(value.Trim(), out var ip) ? ip.ToString() : null;

    private static string? Cut(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= max ? value : value[..max];
}

/// <summary>Riwayat login: dicatat saat login dan verifikasi dua langkah, dibaca pemilik akun dan Admin.</summary>
public class LoginHistory(AppDbContext db, TimeProvider clock, IHttpContextAccessor? http = null)
{
    public const int MaxPageSize = 100;

    /// <summary>Menambah catatan ke DbContext; disimpan oleh pemanggil.</summary>
    public void Record(User? user, string email, bool succeeded, string? failureReason = null, bool usedMfa = false)
    {
        var client = LoginClient.From(http?.HttpContext);
        var normalized = email.Trim().ToLowerInvariant();
        db.LoginAttempts.Add(new LoginAttempt
        {
            UserId = user?.Id,
            Email = normalized.Length <= 256 ? normalized : normalized[..256],
            Succeeded = succeeded,
            FailureReason = succeeded ? null : failureReason,
            UsedMfa = usedMfa,
            IpAddress = client.IpAddress,
            UserAgent = client.UserAgent,
            OccurredAt = clock.GetUtcNow().UtcDateTime,
        });
    }

    /// <summary>Login terakhir milik user sendiri.</summary>
    public Task<List<LoginAttemptResponse>> MineAsync(Guid userId, int take, CancellationToken ct = default) =>
        Project(db.LoginAttempts.AsNoTracking()
                .Where(a => a.UserId == userId)
                .OrderByDescending(a => a.OccurredAt)
                .Take(Math.Clamp(take, 1, MaxPageSize)))
            .ToListAsync(ct);

    public async Task<PagedResult<LoginAttemptResponse>> SearchAsync(LoginHistoryQuery q, CancellationToken ct = default)
    {
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, MaxPageSize);

        var query = db.LoginAttempts.AsNoTracking();
        if (q.UserId is { } userId) query = query.Where(a => a.UserId == userId);
        if (q.Succeeded is { } ok) query = query.Where(a => a.Succeeded == ok);
        if (q.From is { } from) query = query.Where(a => a.OccurredAt >= from);
        if (q.To is { } to) query = query.Where(a => a.OccurredAt < to);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLowerInvariant();
            query = query.Where(a => a.Email.Contains(s)
                || (a.User != null && a.User.FullName.ToLower().Contains(s))
                || (a.IpAddress != null && a.IpAddress.Contains(s)));
        }

        var total = await query.CountAsync(ct);
        // Urut dan potong halaman sebelum diproyeksikan: SQL Server tidak bisa mengurutkan berdasarkan isi record hasil proyeksi.
        var items = await Project(query
                .OrderByDescending(a => a.OccurredAt)
                .Skip((page - 1) * size)
                .Take(size))
            .ToListAsync(ct);
        return new PagedResult<LoginAttemptResponse>(items, page, size, total);
    }

    private static IQueryable<LoginAttemptResponse> Project(IQueryable<LoginAttempt> q) =>
        q.Select(a => new LoginAttemptResponse(
            a.Id, a.UserId, a.Email, a.User != null ? a.User.FullName : null,
            a.Succeeded, a.FailureReason, a.UsedMfa, a.IpAddress, a.UserAgent, a.OccurredAt));
}
