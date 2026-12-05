using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace HRIS.Payroll.Api.Services;

public record EmployeeInfo(
    Guid Id,
    string EmployeeNumber,
    string FullName,
    string Email,
    string Status,
    string DepartmentName,
    string PositionName,
    Guid? UserId)
{
    /// <summary>Karyawan yang digaji: aktif atau sedang cuti.</summary>
    public bool IsPayable => Status is "Active" or "OnLeave";
}

/// <summary>Rekap absensi satu karyawan dalam sebulan, dari Attendance service.</summary>
public record AttendanceSummary(Guid EmployeeId, int PresentDays, int LateMinutes, int UnpaidLeaveDays);

public interface IEmployeeClient
{
    Task<EmployeeInfo?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<EmployeeInfo>> ListAllAsync(CancellationToken ct = default);
}

public interface IAttendanceClient
{
    Task<IReadOnlyList<AttendanceSummary>> MonthSummaryAsync(int year, int month, CancellationToken ct = default);
}

/// <summary>
/// Meneruskan header Authorization dari request yang sedang diproses, supaya service lain
/// memeriksa hak akses user yang sama (Admin/HR).
/// </summary>
public class ForwardAuthorizationHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var auth = accessor.HttpContext?.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrEmpty(auth))
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(auth);
        return base.SendAsync(request, ct);
    }
}

public class HttpEmployeeClient(HttpClient http) : IEmployeeClient
{
    private const int PageSize = 100;

    private record EmployeePage(List<EmployeeInfo> Items, int Page, int PageSize, int TotalCount);

    public async Task<EmployeeInfo?> GetAsync(Guid id, CancellationToken ct = default)
    {
        using var response = await http.GetAsync($"employees/{id}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<EmployeeInfo>(ct);
    }

    public async Task<IReadOnlyList<EmployeeInfo>> ListAllAsync(CancellationToken ct = default)
    {
        var all = new List<EmployeeInfo>();
        for (var page = 1; ; page++)
        {
            var result = await http.GetFromJsonAsync<EmployeePage>($"employees?page={page}&pageSize={PageSize}", ct)
                         ?? throw new HttpRequestException("Jawaban Employee API kosong.");
            all.AddRange(result.Items);
            if (result.Items.Count == 0 || all.Count >= result.TotalCount) return all;
        }
    }
}

public class HttpAttendanceClient(HttpClient http) : IAttendanceClient
{
    public async Task<IReadOnlyList<AttendanceSummary>> MonthSummaryAsync(int year, int month, CancellationToken ct = default) =>
        await http.GetFromJsonAsync<List<AttendanceSummary>>($"attendance/summary?year={year}&month={month}", ct)
        ?? [];
}
