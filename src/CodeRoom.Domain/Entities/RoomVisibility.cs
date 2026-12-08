namespace CodeRoom.Domain.Entities;

public enum RoomVisibility
{
    /// <summary>Only members can open the room; others must be invited or request access.</summary>
    Private = 0,

    /// <summary>Listed in search; any logged-in user can open it as a Viewer.</summary>
    Public = 1,
}
