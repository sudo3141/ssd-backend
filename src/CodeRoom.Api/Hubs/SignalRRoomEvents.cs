using CodeRoom.Infrastructure.Rooms;
using Microsoft.AspNetCore.SignalR;

namespace CodeRoom.Api.Hubs;

/// <summary>Sends changes made through the REST API to everyone connected to the room.</summary>
public sealed class SignalRRoomEvents(IHubContext<RoomHub, IRoomClient> hub, RoomPresence presence) : IRoomEvents
{
    private IRoomClient Room(Guid roomId) => hub.Clients.Group(RoomHub.RoomGroup(roomId));

    public Task FileCreated(Guid roomId, FileItem file) => Room(roomId).FileCreated(file);

    public Task FileUpdated(Guid roomId, FileItem file) => Room(roomId).FileUpdated(file);

    public async Task FileDeleted(Guid roomId, Guid fileId)
    {
        await Room(roomId).FileDeleted(fileId);
        await RefreshPresence(presence.ForgetFiles([fileId]));
    }

    public Task FolderCreated(Guid roomId, FolderItem folder) => Room(roomId).FolderCreated(folder);

    public Task FolderUpdated(Guid roomId, FolderItem folder) => Room(roomId).FolderUpdated(folder);

    public async Task FolderDeleted(Guid roomId, Guid folderId, IReadOnlyList<Guid> fileIds)
    {
        await Room(roomId).FolderDeleted(folderId);
        await RefreshPresence(presence.ForgetFiles(fileIds));
    }

    public Task DocReset(Guid roomId, Guid fileId, int generation) => Room(roomId).DocReset(fileId, generation);

    public Task RoomUpdated(Guid roomId, RoomSettings settings) => Room(roomId).RoomUpdated(settings);

    public async Task RoomDeleted(Guid roomId)
    {
        await Room(roomId).RoomDeleted(roomId);
        presence.ClearRoom(roomId);
    }

    private async Task RefreshPresence(IEnumerable<Guid> roomIds)
    {
        foreach (var roomId in roomIds)
            await Room(roomId).PresenceChanged(presence.Participants(roomId));
    }
}
