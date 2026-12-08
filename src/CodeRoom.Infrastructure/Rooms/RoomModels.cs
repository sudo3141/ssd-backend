using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;

namespace CodeRoom.Infrastructure.Rooms;

// Inputs and read models of the room services. The read models are returned by the API as-is
// (serialized as camelCase JSON, enums as camelCase strings).

public sealed record CreateRoomCommand(string Name, string? Description, RoomVisibility Visibility, string? LanguageKey, int? TemplateId);

/// <summary>PATCH semantics: null leaves a value unchanged; an empty Description or LanguageKey clears it.</summary>
public sealed record UpdateRoomCommand(string? Name, string? Description, RoomVisibility? Visibility, string? LanguageKey);

public sealed record LanguageInfo(int Id, string Key, string Name, string MonacoId, string FileExtension);

public sealed record RoomOwnerInfo(Guid Id, string DisplayName);

public sealed record RoomSummary(
    Guid Id,
    string Name,
    string? Description,
    RoomVisibility Visibility,
    LanguageInfo? Language,
    RoomOwnerInfo Owner,
    // The caller's effective role (Viewer for a non-member of a public room).
    RoomRole MyRole,
    bool IsMember,
    int MemberCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>A room's settings, as broadcast to everyone in it when the Owner changes them.</summary>
public sealed record RoomSettings(Guid Id, string Name, string? Description, RoomVisibility Visibility, LanguageInfo? Language)
{
    public static RoomSettings From(RoomSummary room) => new(room.Id, room.Name, room.Description, room.Visibility, room.Language);
}

public sealed record RoomMemberInfo(Guid UserId, string DisplayName, string Email, string? AvatarUrl, RoomRole Role, DateTimeOffset JoinedAt);

// ---- File tree ----
// The hidden root folder never appears in the API: a parentId / folderId of null means "top level".

public sealed record FolderItem(Guid Id, Guid? ParentId, string Name, string Path);

public sealed record FileItem(Guid Id, Guid? FolderId, string Name, string Path, string Language, int Size, DateTimeOffset UpdatedAt);

public sealed record FileContent(Guid Id, Guid? FolderId, string Name, string Path, string Language, string Content, DateTimeOffset UpdatedAt)
{
    public FileItem ToItem() => new(Id, FolderId, Name, Path, Language, Content.Length, UpdatedAt);
}

public sealed record RoomTree(IReadOnlyList<FolderItem> Folders, IReadOnlyList<FileItem> Files);

public sealed record TemplateInfo(int Id, string Name, string? Description, IReadOnlyList<string> Files);

public sealed record LanguageWithTemplates(int Id, string Key, string Name, string MonacoId, string FileExtension, IReadOnlyList<TemplateInfo> Templates);
