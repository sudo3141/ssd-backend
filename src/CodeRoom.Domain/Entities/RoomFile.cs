namespace CodeRoom.Domain.Entities;

/// <summary>A file in a room's file tree.</summary>
public class RoomFile
{
    /// <summary>1 MiB of text per file is plenty for a coding room and keeps rows reasonable.</summary>
    public const int ContentMaxLength = 1_048_576;

    public Guid Id { get; set; }

    public Guid RoomId { get; set; }
    public Room Room { get; set; } = null!;

    public Guid FolderId { get; set; }
    public RoomFolder Folder { get; set; } = null!;

    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The file's current text. Updated by REST saves now; once the real-time hub exists it is kept
    /// in sync from the collaborative (Yjs) document and used for snapshots and export.
    /// </summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// Version of the collaborative document. Bumped whenever the document is replaced from outside the
    /// editor (a REST save, a snapshot restore): clients holding an older generation must reload the file.
    /// </summary>
    public int DocGeneration { get; set; }

    public ICollection<RoomFileUpdate> Updates { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? UpdatedById { get; set; }
    public User? UpdatedBy { get; set; }
}
