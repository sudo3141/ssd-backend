namespace CodeRoom.Domain.Entities;

/// <summary>
/// A long-lived session token, sent to the browser as an httpOnly cookie and exchanged for new
/// short-lived access tokens. Only a SHA-256 hash is stored, so a database leak does not leak sessions.
/// Tokens are rotated on every use: the old one is revoked and points at its replacement.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>Hex SHA-256 of the token value.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Set on logout, on rotation, or when reuse of an old token is detected.</summary>
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Set when this token was rotated: the token that replaced it.</summary>
    public Guid? ReplacedByTokenId { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;
}
