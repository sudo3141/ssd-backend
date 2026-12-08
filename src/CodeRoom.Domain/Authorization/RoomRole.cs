namespace CodeRoom.Domain.Authorization;

/// <summary>
/// A user's role inside one room. Ordered by privilege, so "at least Editor" is <c>role >= RoomRole.Editor</c>.
/// </summary>
public enum RoomRole
{
    Viewer = 1,
    Editor = 2,
    Owner = 3,
}
