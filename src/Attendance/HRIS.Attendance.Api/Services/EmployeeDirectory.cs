using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HRIS.Attendance.Api.Domain;

namespace HRIS.Attendance.Api.Services;

public record EmployeeInfo(Guid Id, string EmployeeNumber, string FullName, int DepartmentId, string DepartmentName, string Status, string? Email = null)
{
    public bool IsActive => Status == "Active";

    public EmployeeSnapshot ToSnapshot() => new()
    {
        EmployeeId = Id,
        EmployeeNumber = EmployeeNumber,
        EmployeeName = FullName,
        DepartmentId = DepartmentId,
        DepartmentName = DepartmentName,
    };
}

/// <summary>Mencari data karyawan milik user yang sedang login.</summary>
public interface IEmployeeDirectory
{
    /// <returns>Data karyawan, atau null bila akun belum terhubung ke karyawan.</returns>
    Task<EmployeeInfo?> GetCurrentAsync(CancellationToken ct = default);
}

/// <summary>
/// Memanggil GET /employees/me di Employee service dengan token user yang sama
/// (diteruskan dari header Authorization request ini).
/// </summary>
public class HttpEmployeeDirectory(HttpClient http, IHttpContextAccessor accessor) : IEmployeeDirectory
{
    public async Task<EmployeeInfo?> GetCurrentAsync(CancellationToken ct = default)
    {
        var auth = accessor.HttpContext?.Request.Headers.Authorization.ToString();
        using var request = new HttpRequestMessage(HttpMethod.Get, "employees/me");
        if (!string.IsNullOrEmpty(auth))
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(auth);

        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<EmployeeInfo>(ct);
    }
}
