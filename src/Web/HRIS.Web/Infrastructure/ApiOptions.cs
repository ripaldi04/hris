namespace HRIS.Web.Infrastructure;

/// <summary>Alamat service backend. Di Docker memakai nama container, di lokal memakai localhost.</summary>
public class ApiOptions
{
    public const string Section = "Services";

    public string IdentityApi { get; set; } = "http://localhost:5101";
    public string EmployeeApi { get; set; } = "http://localhost:5103";
}

public static class AppRoles
{
    public const string Admin = "Admin";
    public const string HR = "HR";
    public const string Employee = "Employee";
    public const string AdminOrHR = $"{Admin},{HR}";
}
