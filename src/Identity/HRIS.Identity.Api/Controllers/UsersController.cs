using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Domain;
using HRIS.Identity.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRIS.Identity.Api.Controllers;

/// <summary>Manajemen user dan role. Akun baru dibuat oleh Admin atau HR, bukan daftar sendiri.</summary>
[ApiController]
[Route("users")]
[Authorize(Roles = $"{Roles.Admin},{Roles.HR}")]
public class UsersController(UserService users, MfaService mfa, AccountService accounts, LoginHistory history) : ControllerBase
{
    [HttpGet]
    public async Task<IEnumerable<UserResponse>> List(CancellationToken ct) => await users.ListAsync(ct);

    /// <summary>Riwayat login semua akun, termasuk percobaan dengan email yang tidak terdaftar. Khusus Admin.</summary>
    /// <remarks>
    /// <c>search</c> mencari di email, nama, dan alamat IP. <c>succeeded=false</c> hanya menampilkan yang gagal.
    /// <c>from</c>/<c>to</c> dalam UTC, <c>to</c> eksklusif. Maksimal 100 per halaman.
    /// </remarks>
    [Authorize(Roles = Roles.Admin)]
    [HttpGet("logins")]
    [ProducesResponseType<PagedResult<LoginAttemptResponse>>(StatusCodes.Status200OK)]
    public async Task<PagedResult<LoginAttemptResponse>> Logins([FromQuery] LoginHistoryQuery query, CancellationToken ct) =>
        await history.SearchAsync(query, ct);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var user = await users.GetAsync(id, ct);
        return user is null ? NotFound() : Ok(user);
    }

    [HttpPost]
    [ProducesResponseType<UserResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateUserRequest req, CancellationToken ct)
    {
        // HR hanya boleh membuat akun Employee.
        if (!User.IsInRole(Roles.Admin) && req.Roles?.Any(r => !r.Equals(Roles.Employee, StringComparison.OrdinalIgnoreCase)) == true)
            return Forbid();

        var (user, error) = await users.CreateAsync(req, ct);
        return error is not null
            ? Problem(statusCode: 400, title: error)
            : CreatedAtAction(nameof(Get), new { id = user!.Id }, user);
    }

    /// <summary>Mengundang karyawan: akun dibuat tanpa password dan tautan aktivasi dikirim ke emailnya.</summary>
    /// <remarks>
    /// Bila akun dengan email itu sudah ada tapi belum diaktifkan, undangan dikirim ulang (tautan lama tidak berlaku).
    /// Bila akunnya sudah aktif, tidak ada email yang dikirim (<c>outcome: AlreadyActive</c>).
    /// Akun baru selalu berperan Employee.
    /// </remarks>
    [HttpPost("invitations")]
    [ProducesResponseType<InviteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Invite(InviteUserRequest req, CancellationToken ct)
    {
        var invitedBy = User.FindFirstValue("name") ?? "HR";
        var r = await accounts.InviteAsync(req, invitedBy, ct);
        return r.Error is not null
            ? Problem(statusCode: 400, title: r.Error)
            : Ok(new InviteResponse(r.User!, r.Outcome!.Value.ToString()));
    }

    [Authorize(Roles = Roles.Admin)]
    [HttpPut("{id:guid}/roles")]
    public async Task<IActionResult> SetRoles(Guid id, SetRolesRequest req, CancellationToken ct)
    {
        var (user, error) = await users.SetRolesAsync(id, req.Roles, ct);
        if (error is not null) return Problem(statusCode: 400, title: error);
        return user is null ? NotFound() : Ok(user);
    }

    /// <summary>Mengaktifkan atau menonaktifkan akun. HR hanya boleh untuk akun yang perannya Employee saja.</summary>
    /// <remarks>Dipakai otomatis saat status karyawan berubah menjadi keluar (resign/diberhentikan) atau aktif kembali.</remarks>
    [HttpPut("{id:guid}/active")]
    public async Task<IActionResult> SetActive(Guid id, SetActiveRequest req, CancellationToken ct)
    {
        if (!req.IsActive && User.FindFirstValue(JwtRegisteredClaimNames.Sub) == id.ToString())
            return Problem(statusCode: 400, title: "Tidak bisa menonaktifkan akun sendiri.");

        if (!User.IsInRole(Roles.Admin))
        {
            var target = await users.GetAsync(id, ct);
            if (target is null) return NotFound();
            if (target.Roles.Any(r => r != Roles.Employee)) return Forbid();
        }

        var user = await users.SetActiveAsync(id, req.IsActive, ct);
        return user is null ? NotFound() : Ok(user);
    }

    /// <summary>Mereset MFA user (misalnya HP hilang). Semua sesi user dicabut.</summary>
    [Authorize(Roles = Roles.Admin)]
    [HttpPost("{id:guid}/mfa/reset")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResetMfa(Guid id, CancellationToken ct) =>
        await mfa.ResetAsync(id, ct) ? NoContent() : NotFound();
}
