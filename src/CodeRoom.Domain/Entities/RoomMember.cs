using CodeRoom.Domain.Authorization;

namespace CodeRoom.Domain.Entities;

/// <summary>A user's membership in a room, with their room role (Owner / Editor / Viewer).</summary>
public class RoomMember
{
    public Guid RoomId { get; set; }
    public Room Room { get; set; } = null!;

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public RoomRole Role { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
}
