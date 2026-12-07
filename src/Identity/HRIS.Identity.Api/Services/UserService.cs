using HRIS.BuildingBlocks.Audit;
using HRIS.Identity.Api.Contracts;
using HRIS.Identity.Api.Data;
using HRIS.Identity.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Identity.Api.Services;

public class UserService(
    AppDbContext db,
    IPasswordHasher<User> hasher,
    AuthService auth,
    TimeProvider clock,
    IAuditContext? auditContext = null)
{
    private AuditActor Actor => auditContext?.Actor ?? AuditActor.System;

    private static string RoleList(IEnumerable<string> names) => string.Join(", ", names.Order(StringComparer.Ordinal));

    public async Task<List<UserResponse>> ListAsync(CancellationToken ct = default) =>
        await db.Users
            .OrderBy(u => u.Email)
            .Select(u => new UserResponse(
                u.Id, u.Email, u.FullName, u.IsActive,
                u.UserRoles.Select(ur => ur.Role.Name).ToArray(),
                u.CreatedAt,
                u.ActivatedAt))
            .ToListAsync(ct);

    public async Task<UserResponse?> GetAsync(Guid id, CancellationToken ct = default) =>
        await db.Users
            .Where(u => u.Id == id)
            .Select(u => new UserResponse(
                u.Id, u.Email, u.FullName, u.IsActive,
                u.UserRoles.Select(ur => ur.Role.Name).ToArray(),
                u.CreatedAt,
                u.ActivatedAt))
            .SingleOrDefaultAsync(ct);

    public async Task<(UserResponse? User, string? Error)> CreateAsync(CreateUserRequest req, CancellationToken ct = default)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return (null, "Email sudah terdaftar.");

        var roleNames = req.Roles is { Length: > 0 } ? req.Roles : [Roles.Employee];
        var (roles, roleError) = await ResolveRolesAsync(roleNames, ct);
        if (roleError is not null)
            return (null, roleError);

        var user = new User
        {
            Email = email,
            FullName = req.FullName.Trim(),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            // Password langsung ditentukan pembuat akun, jadi akun ini dianggap sudah aktif.
            ActivatedAt = clock.GetUtcNow().UtcDateTime,
        };
        user.PasswordHash = hasher.HashPassword(user, req.Password);
        user.UserRoles = roles!.Select(r => new UserRole { Role = r }).ToList();

        db.Users.Add(user);
        var roleList = RoleList(roles!.Select(r => r.Name));
        db.AddAudit("identity", AuditActions.UserCreated, Actor, "User", user.Id.ToString(), user.FullName,
            $"Membuat akun {user.Email} dengan peran {roleList}", clock.GetUtcNow().UtcDateTime,
            new AuditChanges().Add("Peran", null, roleList));
        await db.SaveChangesAsync(ct);
        return (await GetAsync(user.Id, ct), null);
    }

    public async Task<(UserResponse? User, string? Error)> SetRolesAsync(Guid id, string[] roleNames, CancellationToken ct = default)
    {
        var user = await db.Users.Include(u => u.UserRoles).ThenInclude(ur => ur.Role).SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return (null, null);

        if (roleNames.Length == 0)
            return (null, "Minimal satu role.");

        var (roles, roleError) = await ResolveRolesAsync(roleNames, ct);
        if (roleError is not null)
            return (null, roleError);

        var before = RoleList(user.UserRoles.Select(ur => ur.Role.Name));
        var after = RoleList(roles!.Select(r => r.Name));
        db.UserRoles.RemoveRange(user.UserRoles);
        user.UserRoles = roles!.Select(r => new UserRole { UserId = user.Id, RoleId = r.Id }).ToList();
        if (before != after)
            db.AddAudit("identity", AuditActions.UserRolesChanged, Actor, "User", user.Id.ToString(), user.FullName,
                $"Mengubah peran akun {user.Email} menjadi {after}", clock.GetUtcNow().UtcDateTime,
                new AuditChanges().Add("Peran", before, after));
        await db.SaveChangesAsync(ct);

        // Role baru berlaku saat login berikutnya, jadi sesi lama dicabut.
        await auth.RevokeAllAsync(user.Id, clock.GetUtcNow().UtcDateTime, ct);
        return (await GetAsync(id, ct), null);
    }

    public async Task<UserResponse?> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return null;

        if (user.IsActive != isActive)
            db.AddAudit("identity", isActive ? AuditActions.UserActivated : AuditActions.UserDeactivated, Actor, "User",
                user.Id.ToString(), user.FullName,
                $"{(isActive ? "Mengaktifkan" : "Menonaktifkan")} akun {user.Email}", clock.GetUtcNow().UtcDateTime,
                new AuditChanges().Add("Status akun", user.IsActive ? "Aktif" : "Nonaktif", isActive ? "Aktif" : "Nonaktif"));
        user.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        if (!isActive)
            await auth.RevokeAllAsync(user.Id, clock.GetUtcNow().UtcDateTime, ct);
        return await GetAsync(id, ct);
    }

    private async Task<(List<Role>? Roles, string? Error)> ResolveRolesAsync(string[] names, CancellationToken ct)
    {
        var wanted = names.Select(n => n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var all = await db.Roles.ToListAsync(ct);
        var found = all.Where(r => wanted.Contains(r.Name, StringComparer.OrdinalIgnoreCase)).ToList();
        var unknown = wanted.Where(w => !found.Any(r => r.Name.Equals(w, StringComparison.OrdinalIgnoreCase))).ToList();
        return unknown.Count > 0
            ? (null, $"Role tidak dikenal: {string.Join(", ", unknown)}. Pilihan: {string.Join(", ", Roles.All)}.")
            : (found, null);
    }
}
