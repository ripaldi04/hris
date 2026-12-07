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

/// <summary>Panggilan ke Identity API yang tidak butuh token: login, refresh, logout, aktivasi akun, dan lupa password.</summary>
public class IdentityClient(HttpClient http) : ApiClientBase(http)
{
    /// <summary>
    /// Login langkah pertama. Null bila email/password salah.
    /// Bila MFA aktif, hasilnya berisi <see cref="LoginReply.MfaToken"/> dan belum ada token akses.
    /// </summary>
    public async Task<LoginReply?> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var r = await SendAsync<LoginReply>(HttpMethod.Post, "auth/login", new { email, password }, ct);
        return r.Ok ? r.Value : null;
    }

    /// <summary>Login langkah kedua: kode dari aplikasi authenticator atau kode cadangan.</summary>
    public Task<ApiResult<TokenResponse>> VerifyMfaAsync(string mfaToken, string code, CancellationToken ct = default) =>
        SendAsync<TokenResponse>(HttpMethod.Post, "auth/mfa/verify", new { mfaToken, code }, ct);

    public async Task<TokenResponse?> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var r = await SendAsync<TokenResponse>(HttpMethod.Post, "auth/refresh", new { refreshToken }, ct);
        return r.Ok ? r.Value : null;
    }

    public Task LogoutAsync(string refreshToken, CancellationToken ct = default) =>
        SendAsync<bool>(HttpMethod.Post, "auth/logout", new { refreshToken }, ct);

    /// <summary>Minta tautan reset password. Jawaban API selalu sama, baik email terdaftar maupun tidak.</summary>
    public Task<ApiResult<bool>> ForgotPasswordAsync(string email, CancellationToken ct = default) =>
        SendAsync<bool>(HttpMethod.Post, "auth/password/forgot", new { email }, ct);

    /// <summary>Data pemilik token undangan/reset, atau gagal bila token tidak berlaku.</summary>
    public Task<ApiResult<TokenInfoDto>> CheckTokenAsync(string token, CancellationToken ct = default) =>
        SendAsync<TokenInfoDto>(HttpMethod.Post, "auth/password/check", new { token }, ct);

    public Task<ApiResult<bool>> SetPasswordAsync(string token, string newPassword, CancellationToken ct = default) =>
        SendAsync<bool>(HttpMethod.Post, "auth/password/set", new { token, newPassword }, ct);
}

/// <summary>Pengaturan MFA akun sendiri di Identity API. Butuh token user yang login.</summary>
public class AccountApiClient(HttpClient http) : ApiClientBase(http)
{
    public async Task<MfaStatusDto> MfaStatusAsync(CancellationToken ct = default) =>
        (await SendAsync<MfaStatusDto>(HttpMethod.Get, "auth/mfa", ct: ct)).Value ?? new MfaStatusDto(false, 0);

    public Task<ApiResult<MfaSetupDto>> MfaSetupAsync(CancellationToken ct = default) =>
        SendAsync<MfaSetupDto>(HttpMethod.Post, "auth/mfa/setup", ct: ct);

    public Task<ApiResult<MfaCodesDto>> MfaEnableAsync(string code, CancellationToken ct = default) =>
        SendAsync<MfaCodesDto>(HttpMethod.Post, "auth/mfa/enable", new { code }, ct);

    public Task<ApiResult<MfaCodesDto>> MfaRecoveryCodesAsync(string code, CancellationToken ct = default) =>
        SendAsync<MfaCodesDto>(HttpMethod.Post, "auth/mfa/recovery-codes", new { code }, ct);

    public Task<ApiResult<bool>> MfaDisableAsync(string password, string code, CancellationToken ct = default) =>
        SendAsync<bool>(HttpMethod.Post, "auth/mfa/disable", new { password, code }, ct);

    /// <summary>Login terakhir akun sendiri, terbaru dulu.</summary>
    public async Task<List<LoginAttemptDto>> LoginsAsync(int take = 10, CancellationToken ct = default) =>
        (await SendAsync<List<LoginAttemptDto>>(HttpMethod.Get, $"auth/logins?take={take}", ct: ct)).Value ?? [];
}

/// <summary>Data user di Identity API. Butuh token Admin atau HR.</summary>
public class UsersApiClient(HttpClient http) : ApiClientBase(http)
{
    public async Task<List<UserDto>> ListAsync(CancellationToken ct = default) =>
        (await SendAsync<List<UserDto>>(HttpMethod.Get, "users", ct: ct)).Value ?? [];

    public Task<ApiResult<UserDto>> GetAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<UserDto>(HttpMethod.Get, $"users/{id}", ct: ct);

    /// <summary>Buat akun tanpa password dan kirim email undangan (atau kirim ulang bila belum diaktifkan).</summary>
    public Task<ApiResult<InviteResultDto>> InviteAsync(string email, string fullName, CancellationToken ct = default) =>
        SendAsync<InviteResultDto>(HttpMethod.Post, "users/invitations", new { email, fullName }, ct);

    public Task<ApiResult<UserDto>> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default) =>
        SendAsync<UserDto>(HttpMethod.Put, $"users/{id}/active", new { isActive }, ct);

    /// <summary>Riwayat login semua akun (khusus Admin). Waktu dalam UTC, <paramref name="toUtc"/> eksklusif.</summary>
    public Task<ApiResult<PagedResult<LoginAttemptDto>>> LoginsAsync(
        string? search, bool? succeeded, DateTime? fromUtc, DateTime? toUtc, int page, int pageSize = 25, CancellationToken ct = default)
    {
        var q = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (!string.IsNullOrWhiteSpace(search)) q.Add("search=" + Uri.EscapeDataString(search.Trim()));
        if (succeeded is not null) q.Add($"succeeded={(succeeded.Value ? "true" : "false")}");
        if (fromUtc is not null) q.Add("from=" + Uri.EscapeDataString(fromUtc.Value.ToString("O")));
        if (toUtc is not null) q.Add("to=" + Uri.EscapeDataString(toUtc.Value.ToString("O")));
        return SendAsync<PagedResult<LoginAttemptDto>>(HttpMethod.Get, "users/logins?" + string.Join("&", q), ct: ct);
    }
}

/// <summary>Audit API: log aktivitas. Bila service-nya sedang mati, hasilnya null supaya halaman lain tetap bisa dibuka.</summary>
public class AuditApiClient(HttpClient http, ILogger<AuditApiClient> logger) : ApiClientBase(http)
{
    /// <summary>Semua aktivitas (khusus Admin). <paramref name="action"/> boleh berupa awalan seperti "user.".</summary>
    public Task<ApiResult<PagedResult<AuditLogDto>>?> ListAsync(
        string? search, string? action, DateTime? fromUtc, DateTime? toUtc, int page, int pageSize = 25, CancellationToken ct = default)
    {
        var q = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (!string.IsNullOrWhiteSpace(search)) q.Add("search=" + Uri.EscapeDataString(search.Trim()));
        if (!string.IsNullOrWhiteSpace(action)) q.Add("action=" + Uri.EscapeDataString(action));
        if (fromUtc is not null) q.Add("from=" + Uri.EscapeDataString(fromUtc.Value.ToString("O")));
        if (toUtc is not null) q.Add("to=" + Uri.EscapeDataString(toUtc.Value.ToString("O")));
        return TryAsync(() => SendAsync<PagedResult<AuditLogDto>>(HttpMethod.Get, "audit?" + string.Join("&", q), ct: ct));
    }

    /// <summary>Riwayat perubahan yang terkait satu karyawan (Admin dan HR).</summary>
    public Task<ApiResult<PagedResult<AuditLogDto>>?> EmployeeAsync(Guid employeeId, int pageSize = 10, CancellationToken ct = default) =>
        TryAsync(() => SendAsync<PagedResult<AuditLogDto>>(HttpMethod.Get, $"audit/employee/{employeeId}?pageSize={pageSize}", ct: ct));

    private async Task<ApiResult<T>?> TryAsync<T>(Func<Task<ApiResult<T>>> call)
    {
        try
        {
            return await call();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("Audit API tidak bisa dihubungi: {Error}", ex.Message);
            return null;
        }
    }
}

/// <summary>Attendance API: absensi dan cuti.</summary>
public class AttendanceApiClient(HttpClient http) : ApiClientBase(http)
{
    public async Task<TodayDto> TodayAsync(CancellationToken ct = default) =>
        (await SendAsync<TodayDto>(HttpMethod.Get, "attendance/today", ct: ct)).Value!;

    public Task<ApiResult<AttendanceDto>> CheckInAsync(CancellationToken ct = default) =>
        SendAsync<AttendanceDto>(HttpMethod.Post, "attendance/check-in", ct: ct);

    public Task<ApiResult<AttendanceDto>> CheckOutAsync(CancellationToken ct = default) =>
        SendAsync<AttendanceDto>(HttpMethod.Post, "attendance/check-out", ct: ct);

    public async Task<List<AttendanceDto>> MonthAsync(int year, int month, CancellationToken ct = default) =>
        (await SendAsync<List<AttendanceDto>>(HttpMethod.Get, $"attendance/me?year={year}&month={month}", ct: ct)).Value ?? [];

    public async Task<PagedResult<AttendanceDto>> DailyAsync(DateOnly date, int? departmentId, int page, CancellationToken ct = default) =>
        (await SendAsync<PagedResult<AttendanceDto>>(HttpMethod.Get,
            $"attendance?date={date:yyyy-MM-dd}&page={page}{(departmentId is null ? "" : $"&departmentId={departmentId}")}", ct: ct)).Value
        ?? new PagedResult<AttendanceDto>([], page, 50, 0, 0);

    public Task<ApiResult<LeaveDto>> CreateLeaveAsync(object body, CancellationToken ct = default) =>
        SendAsync<LeaveDto>(HttpMethod.Post, "leaves", body, ct);

    public async Task<List<LeaveDto>> MyLeavesAsync(CancellationToken ct = default) =>
        (await SendAsync<List<LeaveDto>>(HttpMethod.Get, "leaves/me", ct: ct)).Value ?? [];

    public async Task<LeaveBalanceDto?> BalanceAsync(CancellationToken ct = default) =>
        (await SendAsync<LeaveBalanceDto>(HttpMethod.Get, "leaves/balance", ct: ct)).Value;

    public Task<ApiResult<LeaveDto>> CancelLeaveAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<LeaveDto>(HttpMethod.Post, $"leaves/{id}/cancel", ct: ct);

    public async Task<PagedResult<LeaveDto>> LeavesAsync(string? status, int page, CancellationToken ct = default, int pageSize = 20) =>
        (await SendAsync<PagedResult<LeaveDto>>(HttpMethod.Get,
            $"leaves?page={page}&pageSize={pageSize}{(string.IsNullOrEmpty(status) ? "" : "&status=" + Uri.EscapeDataString(status))}", ct: ct)).Value
        ?? new PagedResult<LeaveDto>([], page, pageSize, 0, 0);

    public Task<ApiResult<LeaveDto>> ReviewLeaveAsync(Guid id, bool approve, string? note, CancellationToken ct = default) =>
        SendAsync<LeaveDto>(HttpMethod.Post, $"leaves/{id}/{(approve ? "approve" : "reject")}", new { note }, ct);
}

/// <summary>Payroll API: data gaji, penggajian per periode, dan slip gaji.</summary>
public class PayrollApiClient(HttpClient http) : ApiClientBase(http)
{
    public Task<ApiResult<SalaryDto>> SalaryAsync(Guid employeeId, CancellationToken ct = default) =>
        SendAsync<SalaryDto>(HttpMethod.Get, $"salaries/{employeeId}", ct: ct);

    public Task<ApiResult<SalaryDto>> SaveSalaryAsync(Guid employeeId, object body, CancellationToken ct = default) =>
        SendAsync<SalaryDto>(HttpMethod.Put, $"salaries/{employeeId}", body, ct);

    public async Task<List<PayrollRunDto>> RunsAsync(CancellationToken ct = default) =>
        (await SendAsync<List<PayrollRunDto>>(HttpMethod.Get, "runs", ct: ct)).Value ?? [];

    public Task<ApiResult<PayrollRunDetailDto>> RunAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<PayrollRunDetailDto>(HttpMethod.Get, $"runs/{id}", ct: ct);

    public Task<ApiResult<PayrollRunDetailDto>> CreateRunAsync(int year, int month, CancellationToken ct = default) =>
        SendAsync<PayrollRunDetailDto>(HttpMethod.Post, "runs", new { year, month }, ct);

    public Task<ApiResult<PayrollRunDetailDto>> FinalizeRunAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<PayrollRunDetailDto>(HttpMethod.Post, $"runs/{id}/finalize", ct: ct);

    public async Task<List<PayslipDto>> MyPayslipsAsync(CancellationToken ct = default) =>
        (await SendAsync<List<PayslipDto>>(HttpMethod.Get, "payslips/me", ct: ct)).Value ?? [];

    public Task<ApiResult<PayslipDto>> PayslipAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<PayslipDto>(HttpMethod.Get, $"payslips/{id}", ct: ct);
}

/// <summary>Employee API: departemen, jabatan, dan karyawan.</summary>
public class EmployeeApiClient(HttpClient http) : ApiClientBase(http)
{
    /// <summary>Batas ukuran halaman di Employee API.</summary>
    public const int MaxPageSize = 100;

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
