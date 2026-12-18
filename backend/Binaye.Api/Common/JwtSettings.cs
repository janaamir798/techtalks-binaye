using System.ComponentModel.DataAnnotations;

namespace Binaye.Api.Common;

/// <summary>
/// The "Jwt" configuration section. Issuer/Audience live in appsettings.json; the SigningKey is a
/// secret and comes from .NET User Secrets (development) or the Jwt__SigningKey environment
/// variable (hosted). The app refuses to start if the key is missing or too short.
/// </summary>
public class JwtSettings
{
    [Required] public string Issuer { get; set; } = "";
    [Required] public string Audience { get; set; } = "";

    /// <summary>HMAC-SHA256 needs a key of at least 256 bits (32 bytes).</summary>
    [Required, MinLength(32, ErrorMessage = "Jwt:SigningKey must be at least 32 characters. Set it with dotnet user-secrets.")]
    public string SigningKey { get; set; } = "";

    /// <summary>Token lifetime; 2 hours per TDD §6.3.</summary>
    [Range(1, 1440)] public int ExpiresMinutes { get; set; } = 120;
}
