namespace CodeRoom.Domain.Entities;

/// <summary>A folder in a room's file tree. Only the room's root folder has no parent.</summary>
public class RoomFolder
{
    public Guid Id { get; set; }

    public Guid RoomId { get; set; }
    public Room Room { get; set; } = null!;

    public Guid? ParentId { get; set; }
    public RoomFolder? Parent { get; set; }

    /// <summary>Empty for the root folder.</summary>
    public string Name { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public ICollection<RoomFolder> Children { get; set; } = [];
    public ICollection<RoomFile> Files { get; set; } = [];
}
