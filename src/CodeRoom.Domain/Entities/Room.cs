namespace CodeRoom.Domain.Entities;

/// <summary>A collaborative coding room: a small project with members and a tree of files and folders.</summary>
public class Room
{
    public const int NameMaxLength = 80;
    public const int DescriptionMaxLength = 500;

    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public RoomVisibility Visibility { get; set; }

    /// <summary>Default language (used for new files and shown in listings); optional.</summary>
    public int? LanguageId { get; set; }
    public Language? Language { get; set; }

    public Guid OwnerId { get; set; }
    public User Owner { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<RoomMember> Members { get; set; } = [];
    /// <summary>
    /// All folders, including the hidden root folder (the only one without a parent). Every file and
    /// folder has a parent folder, which lets the database enforce unique names inside a folder.
    /// </summary>
    public ICollection<RoomFolder> Folders { get; set; } = [];
    public ICollection<RoomFile> Files { get; set; } = [];
}
