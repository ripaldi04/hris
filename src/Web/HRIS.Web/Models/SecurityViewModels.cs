using System.ComponentModel.DataAnnotations;

namespace HRIS.Web.Models;

/// <summary>Langkah kedua login: kode MFA.</summary>
public class MfaLoginViewModel
{
    [Required]
    public string MfaToken { get; set; } = string.Empty;

    [Required(ErrorMessage = "Kode wajib diisi.")]
    [StringLength(20, MinimumLength = 6, ErrorMessage = "Kode tidak valid.")]
    [Display(Name = "Kode verifikasi")]
    public string Code { get; set; } = string.Empty;

    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

/// <summary>Halaman pengaturan MFA saat belum aktif: QR code dan konfirmasi kode pertama.</summary>
public class MfaSetupViewModel
{
    /// <summary>Rahasia dalam Base32, ditampilkan untuk diketik manual bila QR tidak bisa dipindai.</summary>
    [Required]
    public string Secret { get; set; } = string.Empty;

    [Required]
    public string OtpAuthUri { get; set; } = string.Empty;

    [Required(ErrorMessage = "Kode wajib diisi.")]
    [RegularExpression(@"^\s*\d{3}\s?\d{3}\s*$", ErrorMessage = "Kode terdiri dari 6 angka.")]
    [Display(Name = "Kode 6 angka dari aplikasi")]
    public string Code { get; set; } = string.Empty;

    /// <summary>Gambar QR dalam SVG (dibuat di server, tanpa layanan luar).</summary>
    public string QrSvg { get; set; } = string.Empty;
}

public class MfaCodeViewModel
{
    [Required(ErrorMessage = "Kode wajib diisi.")]
    [Display(Name = "Kode dari aplikasi atau kode cadangan")]
    public string Code { get; set; } = string.Empty;
}

public class MfaDisableViewModel
{
    [Required(ErrorMessage = "Password wajib diisi.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Kode wajib diisi.")]
    [Display(Name = "Kode dari aplikasi atau kode cadangan")]
    public string Code { get; set; } = string.Empty;
}

public class SecurityViewModel
{
    public bool Enabled { get; init; }
    public int RecoveryCodesLeft { get; init; }

    /// <summary>10 login terakhir akun ini (berhasil dan gagal).</summary>
    public List<HRIS.Web.Infrastructure.LoginAttemptDto> Logins { get; init; } = [];

    public MfaCodeViewModel Regenerate { get; init; } = new();
    public MfaDisableViewModel Disable { get; init; } = new();
}
