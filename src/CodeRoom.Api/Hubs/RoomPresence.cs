using CodeRoom.Domain.Authorization;

namespace CodeRoom.Api.Hubs;

/// <summary>One connection (browser tab) in a room. A user with two tabs open appears twice.</summary>
public sealed record Participant(string ConnectionId, Guid UserId, string DisplayName, RoomRole Role, Guid? ActiveFileId);

/// <summary>
/// Who is connected where (spec FR11). In memory: presence is about live connections, so it does not
/// survive a restart, and clients reconnect and re-join anyway.
/// </summary>
public sealed class RoomPresence
{
    public sealed class Connection(string connectionId, Guid userId, string displayName)
    {
        public string ConnectionId { get; } = connectionId;
        public Guid UserId { get; } = userId;
        public string DisplayName { get; } = displayName;
        public Guid? RoomId { get; set; }
        public RoomRole Role { get; set; }
        public HashSet<Guid> OpenFiles { get; } = [];
        public Guid? ActiveFileId { get; set; }

        public Participant ToParticipant() => new(ConnectionId, UserId, DisplayName, Role, ActiveFileId);
    }

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Connection> _connections = new();

    public void Connect(string connectionId, Guid userId, string displayName)
    {
        lock (_lock)
            _connections[connectionId] = new Connection(connectionId, userId, displayName);
    }

    /// <summary>Removes the connection; returns what it was doing so the caller can clean up.</summary>
    public Connection? Disconnect(string connectionId)
    {
        lock (_lock)
            return _connections.Remove(connectionId, out var connection) ? connection : null;
    }

    /// <summary>A snapshot of the connection's state (null if unknown).</summary>
    public (Guid? RoomId, RoomRole Role, bool HasFileOpen, Guid UserId)? Get(string connectionId, Guid fileId = default)
    {
        lock (_lock)
        {
            return _connections.TryGetValue(connectionId, out var c)
                ? (c.RoomId, c.Role, c.OpenFiles.Contains(fileId), c.UserId)
                : null;
        }
    }

    /// <summary>Joins a room; returns the files the connection had open in its previous room (to leave their groups).</summary>
    public (Guid? PreviousRoom, IReadOnlyList<Guid> ClosedFiles) Join(string connectionId, Guid roomId, RoomRole role)
    {
        lock (_lock)
        {
            var c = _connections[connectionId];
            var previous = c.RoomId;
            var closed = c.OpenFiles.ToList();
            c.RoomId = roomId;
            c.Role = role;
            c.OpenFiles.Clear();
            c.ActiveFileId = null;
            return (previous, closed);
        }
    }

    public (Guid? Room, IReadOnlyList<Guid> ClosedFiles) Leave(string connectionId)
    {
        lock (_lock)
        {
            if (!_connections.TryGetValue(connectionId, out var c))
                return (null, []);
            var room = c.RoomId;
            var closed = c.OpenFiles.ToList();
            c.RoomId = null;
            c.OpenFiles.Clear();
            c.ActiveFileId = null;
            return (room, closed);
        }
    }

    public void OpenFile(string connectionId, Guid fileId)
    {
        lock (_lock)
        {
            var c = _connections[connectionId];
            c.OpenFiles.Add(fileId);
            c.ActiveFileId = fileId;
        }
    }

    public void CloseFile(string connectionId, Guid fileId)
    {
        lock (_lock)
        {
            var c = _connections[connectionId];
            c.OpenFiles.Remove(fileId);
            if (c.ActiveFileId == fileId)
                c.ActiveFileId = null;
        }
    }

    public void SetActiveFile(string connectionId, Guid? fileId)
    {
        lock (_lock)
            _connections[connectionId].ActiveFileId = fileId;
    }

    /// <summary>Forgets a deleted file everywhere; returns the rooms whose presence changed.</summary>
    public IReadOnlyList<Guid> ForgetFiles(IReadOnlyCollection<Guid> fileIds)
    {
        lock (_lock)
        {
            var rooms = new HashSet<Guid>();
            foreach (var c in _connections.Values)
            {
                var hadFile = c.OpenFiles.RemoveWhere(fileIds.Contains) > 0;
                var wasActive = c.ActiveFileId is { } active && fileIds.Contains(active);
                if (wasActive)
                    c.ActiveFileId = null;
                if ((hadFile || wasActive) && c.RoomId is { } room)
                    rooms.Add(room);
            }
            return rooms.ToList();
        }
    }

    /// <summary>Takes everyone out of a deleted room.</summary>
    public void ClearRoom(Guid roomId)
    {
        lock (_lock)
        {
            foreach (var c in _connections.Values.Where(c => c.RoomId == roomId))
            {
                c.RoomId = null;
                c.OpenFiles.Clear();
                c.ActiveFileId = null;
            }
        }
    }

    public IReadOnlyList<Participant> Participants(Guid roomId)
    {
        lock (_lock)
        {
            return _connections.Values
                .Where(c => c.RoomId == roomId)
                .OrderByDescending(c => c.Role)
                .ThenBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Select(c => c.ToParticipant())
                .ToList();
        }
    }
}
