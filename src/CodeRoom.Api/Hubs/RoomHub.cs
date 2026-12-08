using CodeRoom.Api.Auth;
using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;
using CodeRoom.Infrastructure.Collaboration;
using CodeRoom.Infrastructure.Identity;
using CodeRoom.Infrastructure.Rooms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CodeRoom.Api.Hubs;

public sealed record JoinRoomResult(Guid RoomId, RoomRole Role, IReadOnlyList<Participant> Participants);

/// <summary>
/// Real-time room session at <c>/hubs/room</c> (spec FR3, FR10, FR11, FR12). Connect with the access token
/// (<c>?access_token=</c>), call <see cref="JoinRoom"/>, then <see cref="OpenFile"/> for each editor tab.
/// Permissions come from the same rules as the REST API: Viewers can watch and show their cursor,
/// only Owners and Editors can change a document. See docs/realtime-protocol.md for the client flow.
/// </summary>
[Authorize]
public sealed class RoomHub(
    RoomAuthorizer authorizer,
    CollaborativeDocumentStore documents,
    RoomPresence presence) : Hub<IRoomClient>
{
    /// <summary>A single Yjs update is tiny; this only stops abuse. Compaction has its own, larger limit.</summary>
    private const int MaxUpdateBytes = 512 * 1024;

    private const int MaxAwarenessBytes = 16 * 1024;

    public static string RoomGroup(Guid roomId) => $"room:{roomId}";
    public static string FileGroup(Guid fileId) => $"file:{fileId}";

    public override Task OnConnectedAsync()
    {
        var name = Context.User?.FindFirst(AuthClaimTypes.Name)?.Value ?? "Unknown";
        presence.Connect(Context.ConnectionId, Context.User!.GetUserId(), name);
        return base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        // SignalR removes the connection from its groups by itself.
        var connection = presence.Disconnect(Context.ConnectionId);
        if (connection?.RoomId is { } roomId)
            await BroadcastPresence(roomId);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Enter a room (leaving the previous one). Needs at least View access.</summary>
    public async Task<JoinRoomResult> JoinRoom(Guid roomId)
    {
        var role = await authorizer.RequireAsync(roomId, Context.User!.GetUserId(), RoomPermission.View);

        var (previousRoom, closedFiles) = presence.Join(Context.ConnectionId, roomId, role);
        if (previousRoom is { } previous && previous != roomId)
        {
            await LeaveGroups(previous, closedFiles);
            await BroadcastPresence(previous);
        }
        else
        {
            foreach (var fileId in closedFiles)
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, FileGroup(fileId));
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, RoomGroup(roomId));
        await BroadcastPresence(roomId);
        return new JoinRoomResult(roomId, role, presence.Participants(roomId));
    }

    public async Task LeaveRoom()
    {
        var (roomId, closedFiles) = presence.Leave(Context.ConnectionId);
        if (roomId is { } room)
        {
            await LeaveGroups(room, closedFiles);
            await BroadcastPresence(room);
        }
    }

    /// <summary>
    /// Start following a file: returns its generation, text and Yjs log; afterwards DocUpdate and
    /// Awareness events for it arrive. Also marks it as the file you are looking at.
    /// </summary>
    public async Task<OpenedDocument> OpenFile(Guid fileId)
    {
        var roomId = RequireJoinedRoom();
        var document = await documents.OpenAsync(roomId, fileId);

        await Groups.AddToGroupAsync(Context.ConnectionId, FileGroup(fileId));
        presence.OpenFile(Context.ConnectionId, fileId);
        await BroadcastPresence(roomId);
        return document;
    }

    public async Task CloseFile(Guid fileId)
    {
        var roomId = RequireJoinedRoom();
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, FileGroup(fileId));
        presence.CloseFile(Context.ConnectionId, fileId);
        await BroadcastPresence(roomId);
    }

    /// <summary>Which open file (tab) you are looking at, shown to the others; null for none.</summary>
    public async Task SetActiveFile(Guid? fileId)
    {
        var roomId = RequireJoinedRoom();
        if (fileId is { } id)
            RequireOpenFile(id);
        presence.SetActiveFile(Context.ConnectionId, fileId);
        await BroadcastPresence(roomId);
    }

    /// <summary>
    /// Send a local Yjs update. Returns its seq, or null if your <paramref name="generation"/> is stale
    /// (the file was reset): then reopen the file. Owners and Editors only.
    /// </summary>
    public async Task<long?> SendDocUpdate(Guid fileId, int generation, byte[] update)
    {
        var (roomId, _) = RequireEditor(fileId);
        if (update.Length == 0 || update.Length > MaxUpdateBytes)
            throw new HubException("Invalid update size.");

        var result = await documents.AppendAsync(roomId, fileId, generation, update,
            seq => Clients.OthersInGroup(FileGroup(fileId)).DocUpdate(fileId, generation, seq, update));

        if (result.RequestCompaction)
            await Clients.Caller.RequestCompaction(fileId, generation);

        return result.Seq;
    }

    /// <summary>Relay a Yjs awareness update (cursor / selection) to the others viewing the file. Anyone in the room.</summary>
    public Task SendAwareness(Guid fileId, byte[] update)
    {
        RequireJoinedRoom();
        RequireOpenFile(fileId);
        if (update.Length == 0 || update.Length > MaxAwarenessBytes)
            throw new HubException("Invalid awareness update size.");

        return Clients.OthersInGroup(FileGroup(fileId)).Awareness(fileId, Context.ConnectionId, update);
    }

    /// <summary>
    /// Answer to RequestCompaction: the merged Yjs state (Y.encodeStateAsUpdate) and the document's text,
    /// both including every update up to <paramref name="upToSeq"/> (the highest seq you have applied).
    /// Returns false if the generation is stale or upToSeq is unknown. Owners and Editors only.
    /// </summary>
    public async Task<bool> CompactDoc(Guid fileId, int generation, long upToSeq, byte[] state, string text)
    {
        var (roomId, _) = RequireEditor(fileId);
        if (text.Length > RoomFile.ContentMaxLength)
            throw new HubException("A file can be at most 1 MB of text.");

        return await documents.CompactAsync(roomId, fileId, generation, upToSeq, state, text);
    }

    // ---------------- helpers ----------------

    private Guid RequireJoinedRoom() =>
        presence.Get(Context.ConnectionId)?.RoomId ?? throw new HubException("Join a room first.");

    private void RequireOpenFile(Guid fileId)
    {
        if (presence.Get(Context.ConnectionId, fileId) is not { HasFileOpen: true })
            throw new HubException("Open the file first.");
    }

    private (Guid RoomId, RoomRole Role) RequireEditor(Guid fileId)
    {
        var state = presence.Get(Context.ConnectionId, fileId);
        if (state?.RoomId is not { } roomId)
            throw new HubException("Join a room first.");
        if (!RoomPermissions.Allows(state.Value.Role, RoomPermission.EditFiles))
            throw new HubException("Only the room's Owner and Editors can change files.");
        if (!state.Value.HasFileOpen)
            throw new HubException("Open the file first.");
        return (roomId, state.Value.Role);
    }

    private async Task LeaveGroups(Guid roomId, IEnumerable<Guid> fileIds)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, RoomGroup(roomId));
        foreach (var fileId in fileIds)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, FileGroup(fileId));
    }

    private Task BroadcastPresence(Guid roomId) =>
        Clients.Group(RoomGroup(roomId)).PresenceChanged(presence.Participants(roomId));
}
