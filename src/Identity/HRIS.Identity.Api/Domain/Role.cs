namespace HRIS.Identity.Api.Domain;

public class Role
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    public List<UserRole> UserRoles { get; set; } = new();
}

public class UserRole
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string HR = "HR";
    public const string Employee = "Employee";

    public static readonly string[] All = [Admin, HR, Employee];
}
