using System.ComponentModel.DataAnnotations;

namespace HRIS.Identity.Api.Services;

public class JwtOptions
{
    public const string Section = "Jwt";

    [Required] public string Issuer { get; set; } = "hris-identity";
    [Required] public string Audience { get; set; } = "hris";

    /// <summary>Kunci HMAC-SHA256, minimal 32 karakter. Diisi dari environment (Jwt__Key).</summary>
    [Required, MinLength(32)] public string Key { get; set; } = string.Empty;

    [Range(1, 1440)] public int AccessTokenMinutes { get; set; } = 15;
    [Range(1, 90)] public int RefreshTokenDays { get; set; } = 7;
}
