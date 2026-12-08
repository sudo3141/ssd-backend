namespace CodeRoom.Domain.Entities;

/// <summary>
/// One entry of a file's collaborative-editing log: a binary Yjs update, or (after compaction) the merged
/// state of every update up to <see cref="Seq"/>. Replaying all entries in order rebuilds the document.
/// </summary>
public class RoomFileUpdate
{
    public long Id { get; set; }

    public Guid FileId { get; set; }
    public RoomFile File { get; set; } = null!;

    /// <summary>Position in the file's log (increasing, unique per file).</summary>
    public long Seq { get; set; }

    public byte[] Data { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }
}
