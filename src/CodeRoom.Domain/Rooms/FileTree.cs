namespace CodeRoom.Domain.Rooms;

/// <summary>A folder as seen by <see cref="FileTree"/>: just its place in the tree.</summary>
public sealed record FolderNode(Guid Id, Guid? ParentId, string Name);

/// <summary>
/// Read-only view of a room's folder structure, built from all its folders. Answers the questions
/// the file-tree rules need: paths, depth, and whether a move would put a folder inside itself.
/// Rooms are small (tens to hundreds of folders), so loading them all is cheap.
/// </summary>
public sealed class FileTree
{
    /// <summary>
    /// Maximum folder nesting below the root. Keeps paths readable and stays well within
    /// MariaDB's limit of 15 levels for cascading deletes.
    /// </summary>
    public const int MaxDepth = 10;

    private readonly Dictionary<Guid, FolderNode> _folders;
    private readonly ILookup<Guid?, FolderNode> _children;

    public FileTree(IEnumerable<FolderNode> folders)
    {
        _folders = folders.ToDictionary(f => f.Id);
        _children = _folders.Values.ToLookup(f => f.ParentId);
    }

    public IEnumerable<FolderNode> Folders => _folders.Values;

    public bool Contains(Guid folderId) => _folders.ContainsKey(folderId);

    /// <summary>Depth below the root: the root is 0, its direct subfolders 1, and so on.</summary>
    public int Depth(Guid folderId)
    {
        var depth = 0;
        var current = _folders[folderId];
        while (current.ParentId is { } parentId)
        {
            depth++;
            current = _folders[parentId];
        }
        return depth;
    }

    /// <summary>How many levels the folder's subtree adds below it (0 for a folder without subfolders).</summary>
    public int SubtreeHeight(Guid folderId)
    {
        var children = _children[folderId].ToList();
        return children.Count == 0 ? 0 : 1 + children.Max(c => SubtreeHeight(c.Id));
    }

    /// <summary>True if <paramref name="folderId"/> is <paramref name="ancestorId"/> or lies somewhere inside it.</summary>
    public bool IsSameOrInside(Guid folderId, Guid ancestorId)
    {
        Guid? current = folderId;
        while (current is { } id)
        {
            if (id == ancestorId)
                return true;
            current = _folders[id].ParentId;
        }
        return false;
    }

    /// <summary>The folder's path from the root, e.g. "src/utils" ("" for the root).</summary>
    public string PathOf(Guid folderId)
    {
        var segments = new List<string>();
        var current = _folders[folderId];
        while (current.ParentId is { } parentId)
        {
            segments.Add(current.Name);
            current = _folders[parentId];
        }
        segments.Reverse();
        return string.Join('/', segments);
    }

    /// <summary>Path of an item called <paramref name="name"/> inside <paramref name="folderId"/>.</summary>
    public string PathOf(Guid folderId, string name)
    {
        var folderPath = PathOf(folderId);
        return folderPath.Length == 0 ? name : $"{folderPath}/{name}";
    }
}
