using System.ComponentModel.DataAnnotations;
using HRIS.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HRIS.Web.Models;

public class LoginViewModel
{
    [Required(ErrorMessage = "Email wajib diisi.")]
    [EmailAddress(ErrorMessage = "Format email tidak valid.")]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password wajib diisi.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Ingat saya")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class ForgotPasswordViewModel
{
    [Required(ErrorMessage = "Email wajib diisi.")]
    [EmailAddress(ErrorMessage = "Format email tidak valid.")]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;
}

/// <summary>Form buat password dari tautan email (undangan akun atau lupa password).</summary>
public class SetPasswordViewModel
{
    [Required]
    public string Token { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password wajib diisi.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "Password minimal 8 karakter.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password baru")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ulangi password.")]
    [Compare(nameof(NewPassword), ErrorMessage = "Kedua password tidak sama.")]
    [DataType(DataType.Password)]
    [Display(Name = "Ulangi password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    /// <summary>Data pemilik token untuk sapaan di halaman. Null bila token tidak berlaku.</summary>
    public TokenInfoDto? Info { get; set; }
}

public class EmployeeListViewModel
{
    public PagedResult<EmployeeDto> Result { get; set; } = new([], 1, 20, 0, 0);
    public string? Search { get; set; }
    public int? DepartmentId { get; set; }
    public string? Status { get; set; }
    public List<SelectListItem> Departments { get; set; } = [];
}

public class EmployeeFormViewModel
{
    public Guid? Id { get; set; }
    public string? EmployeeNumber { get; set; }

    [Required(ErrorMessage = "Nama wajib diisi."), StringLength(150)]
    [Display(Name = "Nama lengkap")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email wajib diisi."), EmailAddress(ErrorMessage = "Format email tidak valid."), StringLength(256)]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [StringLength(30)]
    [Display(Name = "No. telepon")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Tanggal masuk wajib diisi.")]
    [DataType(DataType.Date)]
    [Display(Name = "Tanggal masuk")]
    public DateOnly? HireDate { get; set; }

    [Required(ErrorMessage = "Pilih departemen.")]
    [Display(Name = "Departemen")]
    public int? DepartmentId { get; set; }

    [Required(ErrorMessage = "Pilih jabatan.")]
    [Display(Name = "Jabatan")]
    public int? PositionId { get; set; }

    [Display(Name = "Akun login")]
    public Guid? UserId { get; set; }

    public List<SelectListItem> Departments { get; set; } = [];
    public List<PositionDto> Positions { get; set; } = [];
    public List<SelectListItem> Users { get; set; } = [];

    public object ToRequest() => new
    {
        FullName, Email, Phone,
        HireDate = HireDate!.Value,
        DepartmentId = DepartmentId!.Value,
        PositionId = PositionId!.Value,
        UserId,
    };

    public static EmployeeFormViewModel From(EmployeeDto e) => new()
    {
        Id = e.Id,
        EmployeeNumber = e.EmployeeNumber,
        FullName = e.FullName,
        Email = e.Email,
        Phone = e.Phone,
        HireDate = e.HireDate,
        DepartmentId = e.DepartmentId,
        PositionId = e.PositionId,
        UserId = e.UserId,
    };
}

public class DepartmentFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Kode wajib diisi."), StringLength(20)]
    [Display(Name = "Kode")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nama wajib diisi."), StringLength(100)]
    [Display(Name = "Nama departemen")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Aktif")]
    public bool IsActive { get; set; } = true;

    public object ToRequest() => new { Code, Name, IsActive };
}

public class PositionFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Kode wajib diisi."), StringLength(20)]
    [Display(Name = "Kode")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nama wajib diisi."), StringLength(100)]
    [Display(Name = "Nama jabatan")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Pilih departemen.")]
    [Display(Name = "Departemen")]
    public int? DepartmentId { get; set; }

    [Display(Name = "Aktif")]
    public bool IsActive { get; set; } = true;

    public List<SelectListItem> Departments { get; set; } = [];

    public object ToRequest() => new { Code, Name, DepartmentId = DepartmentId!.Value, IsActive };
}
