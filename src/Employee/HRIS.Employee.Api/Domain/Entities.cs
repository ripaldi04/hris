namespace HRIS.Employee.Api.Domain;

public class Department
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public List<Position> Positions { get; set; } = new();
    public List<Employee> Employees { get; set; } = new();
}

/// <summary>Jabatan. Setiap jabatan milik satu departemen.</summary>
public class Position
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;

    public List<Employee> Employees { get; set; } = new();
}

public enum EmploymentStatus
{
    Active = 1,
    OnLeave = 2,
    Resigned = 3,
    Terminated = 4,
}

public class Employee
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nomor induk karyawan, dibuat otomatis: EMP-00001, EMP-00002, ...</summary>
    public string EmployeeNumber { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public DateOnly HireDate { get; set; }
    public EmploymentStatus Status { get; set; } = EmploymentStatus.Active;

    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;

    public int PositionId { get; set; }
    public Position Position { get; set; } = null!;

    /// <summary>Id akun di Identity service (claim `sub`), bila karyawan punya akun login.</summary>
    public Guid? UserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
