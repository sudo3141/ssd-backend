namespace CodeRoom.Domain.Authorization;

/// <summary>
/// Application-wide roles. Visitors are simply unauthenticated; every account is a user;
/// administrators additionally have the Admin role (CMS access).
/// Room-level roles (Owner / Editor / Viewer) are separate and stored per room.
/// </summary>
public static class Roles
{
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Admin];
}
