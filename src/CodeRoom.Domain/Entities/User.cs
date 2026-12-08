using Microsoft.AspNetCore.Identity;

namespace CodeRoom.Domain.Entities;

/// <summary>
/// An account. Email, password hash, lockout etc. come from ASP.NET Core Identity;
/// the UserName is always the email address.
/// </summary>
public class User : IdentityUser<Guid>
{
    public const int DisplayNameMaxLength = 50;

    /// <summary>Name shown to other users in rooms, chat and presence.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>URL of the profile picture (set by the media/profile feature).</summary>
    public string? AvatarUrl { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
}
