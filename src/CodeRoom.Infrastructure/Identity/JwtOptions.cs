using System.ComponentModel.DataAnnotations;

namespace CodeRoom.Infrastructure.Identity;

/// <summary>
/// Bound from the "Jwt" configuration section. The signing key is a secret:
/// user-secrets in Development, appsettings.Live.local.json for Live, Jwt__SigningKey env var in Production.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    /// <summary>HMAC-SHA256 key. At least 32 characters; generate with: openssl rand -base64 48</summary>
    [Required, MinLength(32)]
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Lifetime of access tokens. Short, because they cannot be revoked.</summary>
    [Range(1, 60)]
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Lifetime of refresh tokens (how long a user stays logged in without activity).</summary>
    [Range(1, 90)]
    public int RefreshTokenDays { get; set; } = 14;
}
