namespace HRIS.Identity.Api.Domain;

/// <summary>Satu percobaan login (berhasil atau gagal). Hanya ditambah, tidak pernah diubah.</summary>
public class LoginAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Null bila email yang dicoba tidak terdaftar.</summary>
    public Guid? UserId { get; set; }
    public User? User { get; set; }

    /// <summary>Email yang diketik saat login (sudah dinormalisasi).</summary>
    public string Email { get; set; } = "";

    public bool Succeeded { get; set; }

    /// <summary>Kode alasan gagal, lihat <see cref="LoginFailureReasons"/>. Null bila berhasil.</summary>
    public string? FailureReason { get; set; }

    /// <summary>Login ini melewati verifikasi dua langkah.</summary>
    public bool UsedMfa { get; set; }

    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public DateTime OccurredAt { get; set; }
}

/// <summary>Alasan login gagal. Kode ini disimpan, jadi hanya boleh ditambah.</summary>
public static class LoginFailureReasons
{
    /// <summary>Email tidak terdaftar.</summary>
    public const string UnknownAccount = "unknown-account";

    /// <summary>Password salah.</summary>
    public const string WrongPassword = "wrong-password";

    /// <summary>Akun undangan yang belum membuat password.</summary>
    public const string NotActivated = "not-activated";

    /// <summary>Akun dinonaktifkan.</summary>
    public const string Inactive = "inactive";

    /// <summary>Kode verifikasi dua langkah salah.</summary>
    public const string MfaFailed = "mfa-failed";

    /// <summary>Verifikasi dua langkah terkunci karena terlalu banyak kode salah.</summary>
    public const string MfaLocked = "mfa-locked";
}
