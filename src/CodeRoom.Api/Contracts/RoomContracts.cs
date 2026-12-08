using System.ComponentModel.DataAnnotations;
using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Rooms;

namespace CodeRoom.Api.Contracts;

// Request bodies for rooms and their file trees. Responses are the read models from
// CodeRoom.Infrastructure.Rooms (RoomSummary, RoomTree, FileContent, ...).

public sealed class CreateRoomRequest
{
    [Required(ErrorMessage = "Room name is required.")]
    [MaxLength(Room.NameMaxLength, ErrorMessage = "Room name must be at most 80 characters.")]
    public string Name { get; init; } = string.Empty;

    [MaxLength(Room.DescriptionMaxLength, ErrorMessage = "Description must be at most 500 characters.")]
    public string? Description { get; init; }

    /// <summary>"private" (default) or "public".</summary>
    public RoomVisibility Visibility { get; init; } = RoomVisibility.Private;

    /// <summary>Language key from GET /api/languages, e.g. "python". Optional.</summary>
    [MaxLength(32)]
    public string? LanguageKey { get; init; }

    /// <summary>Starter template id from GET /api/languages. Omit for an empty room.</summary>
    public int? TemplateId { get; init; }
}

/// <summary>Only the properties that are sent are changed. An empty description or languageKey clears it.</summary>
public sealed class UpdateRoomRequest
{
    [MinLength(1, ErrorMessage = "Room name cannot be empty.")]
    [MaxLength(Room.NameMaxLength, ErrorMessage = "Room name must be at most 80 characters.")]
    public string? Name { get; init; }

    [MaxLength(Room.DescriptionMaxLength, ErrorMessage = "Description must be at most 500 characters.")]
    public string? Description { get; init; }

    public RoomVisibility? Visibility { get; init; }

    [MaxLength(32)]
    public string? LanguageKey { get; init; }
}

public sealed class CreateFolderRequest
{
    /// <summary>Parent folder id; null or omitted for the top level.</summary>
    public Guid? ParentId { get; init; }

    [Required(ErrorMessage = "Name is required.")]
    [MaxLength(FileNames.MaxLength, ErrorMessage = "Name must be at most 255 characters.")]
    public string Name { get; init; } = string.Empty;
}

public sealed class CreateFileRequest
{
    /// <summary>Folder id; null or omitted for the top level.</summary>
    public Guid? FolderId { get; init; }

    [Required(ErrorMessage = "Name is required.")]
    [MaxLength(FileNames.MaxLength, ErrorMessage = "Name must be at most 255 characters.")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Initial text; empty if omitted.</summary>
    public string? Content { get; init; }
}

public sealed class RenameRequest
{
    [Required(ErrorMessage = "Name is required.")]
    [MaxLength(FileNames.MaxLength, ErrorMessage = "Name must be at most 255 characters.")]
    public string Name { get; init; } = string.Empty;
}

public sealed class MoveFolderRequest
{
    /// <summary>New parent folder id; null for the top level.</summary>
    public Guid? ParentId { get; init; }
}

public sealed class MoveFileRequest
{
    /// <summary>New folder id; null for the top level.</summary>
    public Guid? FolderId { get; init; }
}

public sealed class UpdateFileContentRequest
{
    [Required(AllowEmptyStrings = true, ErrorMessage = "Content is required (it may be empty).")]
    public string Content { get; init; } = string.Empty;
}

public sealed class UpdateProfileRequest
{
    [Required(ErrorMessage = "Display name is required.")]
    [MinLength(2, ErrorMessage = "Display name must be at least 2 characters.")]
    [MaxLength(User.DisplayNameMaxLength, ErrorMessage = "Display name must be at most 50 characters.")]
    public string DisplayName { get; init; } = string.Empty;
}
