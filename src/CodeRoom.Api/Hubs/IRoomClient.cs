using CodeRoom.Infrastructure.Rooms;

namespace CodeRoom.Api.Hubs;

/// <summary>Events the server sends to clients connected to <see cref="RoomHub"/>. Binary data is base64 in JSON.</summary>
public interface IRoomClient
{
    /// <summary>Who is in the room and which file each connection is looking at. Sent on every change.</summary>
    Task PresenceChanged(IReadOnlyList<Participant> participants);

    /// <summary>A Yjs update for an open file. Apply it if <paramref name="generation"/> matches yours.</summary>
    Task DocUpdate(Guid fileId, int generation, long seq, byte[] update);

    /// <summary>A Yjs awareness update (cursor, selection, name) from another connection.</summary>
    Task Awareness(Guid fileId, string connectionId, byte[] update);

    /// <summary>Please send the merged document state with CompactDoc (see <see cref="RoomHub.CompactDoc"/>).</summary>
    Task RequestCompaction(Guid fileId, int generation);

    /// <summary>The document was replaced from outside the editor: drop your copy and call OpenFile again.</summary>
    Task DocReset(Guid fileId, int generation);

    Task FileCreated(FileItem file);
    Task FileUpdated(FileItem file);
    Task FileDeleted(Guid fileId);
    Task FolderCreated(FolderItem folder);
    Task FolderUpdated(FolderItem folder);
    Task FolderDeleted(Guid folderId);
    Task RoomUpdated(RoomSettings settings);
    Task RoomDeleted(Guid roomId);
}
