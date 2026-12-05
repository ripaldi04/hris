using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HRIS.Web.Infrastructure;

public abstract class ApiClientBase(HttpClient http)
{
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    protected HttpClient Http => http;

    protected async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, object? body = null, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = JsonContent.Create(body, options: Json);

        using var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
        {
            var value = response.StatusCode == HttpStatusCode.NoContent || typeof(T) == typeof(bool)
                ? default
                : await response.Content.ReadFromJsonAsync<T>(Json, ct);
            return new ApiResult<T>(response.StatusCode, value, null);
        }

        return new ApiResult<T>(response.StatusCode, default, await ReadErrorAsync(response, ct));
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json, ct);
            if (problem.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
                return string.Join(" ", errors.EnumerateObject().SelectMany(e => e.Value.EnumerateArray().Select(v => v.GetString())));
            if (problem.TryGetProperty("title", out var title))
                return title.GetString() ?? response.ReasonPhrase ?? "Terjadi kesalahan.";
        }
        catch (JsonException) { }
        return $"Terjadi kesalahan ({(int)response.StatusCode}).";
    }
}

/// <summary>Panggilan ke Identity API yang tidak butuh token: login, refresh, logout.</summary>
public class IdentityClient(HttpClient http) : ApiClientBase(http)
{
    public async Task<TokenResponse?> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var r = await SendAsync<TokenResponse>(HttpMethod.Post, "auth/login", new { email, password }, ct);
        return r.Ok ? r.Value : null;
    }

    public async Task<TokenResponse?> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var r = await SendAsync<TokenResponse>(HttpMethod.Post, "auth/refresh", new { refreshToken }, ct);
        return r.Ok ? r.Value : null;
    }

    public Task LogoutAsync(string refreshToken, CancellationToken ct = default) =>
        SendAsync<bool>(HttpMethod.Post, "auth/logout", new { refreshToken }, ct);
}

/// <summary>Data user di Identity API. Butuh token Admin atau HR.</summary>
public class UsersApiClient(HttpClient http) : ApiClientBase(http)
{
    public async Task<List<UserDto>> ListAsync(CancellationToken ct = default) =>
        (await SendAsync<List<UserDto>>(HttpMethod.Get, "users", ct: ct)).Value ?? [];
}

/// <summary>Employee API: departemen, jabatan, dan karyawan.</summary>
public class EmployeeApiClient(HttpClient http) : ApiClientBase(http)
{
    // Departemen
    public async Task<List<DepartmentDto>> DepartmentsAsync(bool includeInactive = false, CancellationToken ct = default) =>
        (await SendAsync<List<DepartmentDto>>(HttpMethod.Get, $"departments?includeInactive={includeInactive}", ct: ct)).Value ?? [];

    public Task<ApiResult<DepartmentDto>> DepartmentAsync(int id, CancellationToken ct = default) =>
        SendAsync<DepartmentDto>(HttpMethod.Get, $"departments/{id}", ct: ct);

    public Task<ApiResult<DepartmentDto>> SaveDepartmentAsync(int? id, object body, CancellationToken ct = default) =>
        id is null
            ? SendAsync<DepartmentDto>(HttpMethod.Post, "departments", body, ct)
            : SendAsync<DepartmentDto>(HttpMethod.Put, $"departments/{id}", body, ct);

    public Task<ApiResult<bool>> DeleteDepartmentAsync(int id, CancellationToken ct = default) =>
        SendAsync<bool>(HttpMethod.Delete, $"departments/{id}", ct: ct);

    // Jabatan
    public async Task<List<PositionDto>> PositionsAsync(int? departmentId = null, bool includeInactive = false, CancellationToken ct = default) =>
        (await SendAsync<List<PositionDto>>(HttpMethod.Get, $"positions?includeInactive={includeInactive}{(departmentId is null ? "" : $"&departmentId={departmentId}")}", ct: ct)).Value ?? [];

    public Task<ApiResult<PositionDto>> PositionAsync(int id, CancellationToken ct = default) =>
        SendAsync<PositionDto>(HttpMethod.Get, $"positions/{id}", ct: ct);

    public Task<ApiResult<PositionDto>> SavePositionAsync(int? id, object body, CancellationToken ct = default) =>
        id is null
            ? SendAsync<PositionDto>(HttpMethod.Post, "positions", body, ct)
            : SendAsync<PositionDto>(HttpMethod.Put, $"positions/{id}", body, ct);

    public Task<ApiResult<bool>> DeletePositionAsync(int id, CancellationToken ct = default) =>
        SendAsync<bool>(HttpMethod.Delete, $"positions/{id}", ct: ct);

    // Karyawan
    public async Task<PagedResult<EmployeeDto>> EmployeesAsync(string? search, int? departmentId, string? status, int page, int pageSize = 20, CancellationToken ct = default)
    {
        var q = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (!string.IsNullOrWhiteSpace(search)) q.Add("search=" + Uri.EscapeDataString(search));
        if (departmentId is not null) q.Add($"departmentId={departmentId}");
        if (!string.IsNullOrWhiteSpace(status)) q.Add("status=" + Uri.EscapeDataString(status));
        return (await SendAsync<PagedResult<EmployeeDto>>(HttpMethod.Get, "employees?" + string.Join("&", q), ct: ct)).Value
               ?? new PagedResult<EmployeeDto>([], page, pageSize, 0, 0);
    }

    public Task<ApiResult<EmployeeDto>> EmployeeAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<EmployeeDto>(HttpMethod.Get, $"employees/{id}", ct: ct);

    public Task<ApiResult<EmployeeDto>> MeAsync(CancellationToken ct = default) =>
        SendAsync<EmployeeDto>(HttpMethod.Get, "employees/me", ct: ct);

    public Task<ApiResult<EmployeeDto>> SaveEmployeeAsync(Guid? id, object body, CancellationToken ct = default) =>
        id is null
            ? SendAsync<EmployeeDto>(HttpMethod.Post, "employees", body, ct)
            : SendAsync<EmployeeDto>(HttpMethod.Put, $"employees/{id}", body, ct);

    public Task<ApiResult<EmployeeDto>> SetStatusAsync(Guid id, string status, CancellationToken ct = default) =>
        SendAsync<EmployeeDto>(HttpMethod.Put, $"employees/{id}/status", new { status }, ct);
}
