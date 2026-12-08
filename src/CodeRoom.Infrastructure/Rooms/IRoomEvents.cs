namespace CodeRoom.Infrastructure.Rooms;

/// <summary>
/// Changes made through the REST API that everyone in the room must see immediately (spec FR3, FR9).
/// Implemented by the Api with SignalR (RoomHub); the Infrastructure layer does not know about SignalR.
/// </summary>
public interface IRoomEvents
{
    Task FileCreated(Guid roomId, FileItem file);

    /// <summary>Renamed, moved or saved.</summary>
    Task FileUpdated(Guid roomId, FileItem file);

    Task FileDeleted(Guid roomId, Guid fileId);

    Task FolderCreated(Guid roomId, FolderItem folder);

    /// <summary>Renamed or moved. Paths of everything inside it change too; clients recompute them from parent ids.</summary>
    Task FolderUpdated(Guid roomId, FolderItem folder);

    /// <summary>The folder and everything inside it (including <paramref name="fileIds"/>) were deleted.</summary>
    Task FolderDeleted(Guid roomId, Guid folderId, IReadOnlyList<Guid> fileIds);

    /// <summary>The file's collaborative document was replaced; clients must reopen it.</summary>
    Task DocReset(Guid roomId, Guid fileId, int generation);

    Task RoomUpdated(Guid roomId, RoomSettings settings);

    Task RoomDeleted(Guid roomId);
}
