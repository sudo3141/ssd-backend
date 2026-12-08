using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Domain.Rooms;
using CodeRoom.Infrastructure.Collaboration;
using CodeRoom.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace CodeRoom.Infrastructure.Rooms;

/// <summary>
/// A room's files and folders (spec FR9). Reading needs View; every change needs EditFiles
/// (Owner / Editor). The hidden root folder is never exposed: a null parent means "top level".
/// </summary>
public sealed class FileTreeService(
    AppDbContext db,
    RoomAuthorizer authorizer,
    CollaborativeDocumentStore documents,
    IRoomEvents events,
    TimeProvider time)
{
    public async Task<RoomTree> GetTreeAsync(Guid roomId, Guid userId, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.View, ct);
        var (tree, rootId) = await LoadTreeAsync(roomId, ct);

        var folders = tree.Folders.Where(f => f.Id != rootId);

        var files = await db.RoomFiles
            .Where(f => f.RoomId == roomId)
            .Select(f => new { f.Id, f.FolderId, f.Name, Size = f.Content.Length, f.UpdatedAt })
            .ToListAsync(ct);

        return new RoomTree(
            folders
                .Select(f => new FolderItem(f.Id, ToApiParent(f.ParentId!.Value, rootId), f.Name, tree.PathOf(f.Id)))
                .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            files
                .Select(f => new FileItem(f.Id, ToApiParent(f.FolderId, rootId), f.Name, tree.PathOf(f.FolderId, f.Name),
                    FileLanguages.MonacoIdFor(f.Name), f.Size, f.UpdatedAt))
                .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ToList());
    }

    // ---------------- Folders ----------------

    public async Task<FolderItem> CreateFolderAsync(Guid roomId, Guid userId, Guid? parentId, string name, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.EditFiles, ct);
        var (tree, rootId) = await LoadTreeAsync(roomId, ct);

        var parent = ResolveParent(tree, rootId, parentId, "parentId");
        ValidateName(name);
        if (tree.Depth(parent) + 1 > FileTree.MaxDepth)
            throw new DomainValidationException("parentId", $"Folders can be nested at most {FileTree.MaxDepth} levels deep.");
        await EnsureNameIsFreeAsync(parent, name, exceptId: null, ct);

        var folder = new RoomFolder
        {
            Id = Guid.CreateVersion7(), RoomId = roomId, ParentId = parent, Name = name, CreatedAt = time.GetUtcNow(),
        };
        db.RoomFolders.Add(folder);
        await SaveAsync(roomId, ct);

        var item = new FolderItem(folder.Id, ToApiParent(parent, rootId), name, tree.PathOf(parent, name));
        await events.FolderCreated(roomId, item);
        return item;
    }

    public async Task<FolderItem> RenameFolderAsync(Guid roomId, Guid userId, Guid folderId, string name, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.EditFiles, ct);
        var folder = await FindFolderAsync(roomId, folderId, ct);
        ValidateName(name);

        if (folder.Name != name)
        {
            await EnsureNameIsFreeAsync(folder.ParentId!.Value, name, exceptId: folder.Id, ct);
            folder.Name = name;
            await SaveAsync(roomId, ct);
            var renamed = await FolderItemAsync(roomId, folder, ct);
            await events.FolderUpdated(roomId, renamed);
            return renamed;
        }

        return await FolderItemAsync(roomId, folder, ct);
    }

    public async Task<FolderItem> MoveFolderAsync(Guid roomId, Guid userId, Guid folderId, Guid? targetParentId, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.EditFiles, ct);
        var folder = await FindFolderAsync(roomId, folderId, ct);
        var (tree, rootId) = await LoadTreeAsync(roomId, ct);
        var target = ResolveParent(tree, rootId, targetParentId, "parentId");

        if (target == folder.ParentId)
            return await FolderItemAsync(roomId, folder, ct);

        if (tree.IsSameOrInside(target, folder.Id))
            throw new DomainValidationException("parentId", "A folder cannot be moved into itself or one of its subfolders.");
        if (tree.Depth(target) + 1 + tree.SubtreeHeight(folder.Id) > FileTree.MaxDepth)
            throw new DomainValidationException("parentId", $"Folders can be nested at most {FileTree.MaxDepth} levels deep.");
        await EnsureNameIsFreeAsync(target, folder.Name, exceptId: folder.Id, ct);

        folder.ParentId = target;
        await SaveAsync(roomId, ct);

        var moved = await FolderItemAsync(roomId, folder, ct);
        await events.FolderUpdated(roomId, moved);
        return moved;
    }

    /// <summary>Deletes the folder with everything inside it (the database cascades down the tree).</summary>
    public async Task DeleteFolderAsync(Guid roomId, Guid userId, Guid folderId, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.EditFiles, ct);
        var folder = await FindFolderAsync(roomId, folderId, ct);

        // Files inside the folder (at any depth): their in-memory documents must be dropped too.
        var (tree, _) = await LoadTreeAsync(roomId, ct);
        var deletedFolders = tree.Folders.Where(f => tree.IsSameOrInside(f.Id, folder.Id)).Select(f => f.Id).ToList();
        var deletedFiles = await db.RoomFiles
            .Where(f => f.RoomId == roomId && deletedFolders.Contains(f.FolderId))
            .Select(f => f.Id)
            .ToListAsync(ct);

        await db.RoomFolders.Where(f => f.Id == folder.Id).ExecuteDeleteAsync(ct);
        await documents.ForgetAsync(deletedFiles);
        await TouchRoomAsync(roomId, ct);
        await events.FolderDeleted(roomId, folder.Id, deletedFiles);
    }

    // ---------------- Files ----------------

    public async Task<FileContent> CreateFileAsync(Guid roomId, Guid userId, Guid? folderId, string name, string? content, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.EditFiles, ct);
        var (tree, rootId) = await LoadTreeAsync(roomId, ct);

        var folder = ResolveParent(tree, rootId, folderId, "folderId");
        ValidateName(name);
        ValidateContent(content ?? string.Empty);
        await EnsureNameIsFreeAsync(folder, name, exceptId: null, ct);

        var now = time.GetUtcNow();
        var file = new RoomFile
        {
            Id = Guid.CreateVersion7(),
            RoomId = roomId,
            FolderId = folder,
            Name = name,
            Content = content ?? string.Empty,
            CreatedAt = now,
            UpdatedAt = now,
            UpdatedById = userId,
        };
        db.RoomFiles.Add(file);
        await SaveAsync(roomId, ct);

        var created = ToContent(file, tree, rootId);
        await events.FileCreated(roomId, created.ToItem());
        return created;
    }

    public async Task<FileContent> GetFileAsync(Guid roomId, Guid userId, Guid fileId, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.View, ct);
        var file = await FindFileAsync(roomId, fileId, ct);
        var (tree, rootId) = await LoadTreeAsync(roomId, ct);
        return ToContent(file, tree, rootId);
    }

    public async Task<FileContent> RenameFileAsync(Guid roomId, Guid userId, Guid fileId, string name, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.EditFiles, ct);
        var file = await FindFileAsync(roomId, fileId, ct);
        ValidateName(name);

        if (file.Name != name)
        {
            await EnsureNameIsFreeAsync(file.FolderId, name, exceptId: file.Id, ct);
            file.Name = name;
            Touch(file, userId);
            await SaveAsync(roomId, ct);
            await events.FileUpdated(roomId, (await ContentAsync(roomId, file, ct)).ToItem());
        }

        return await ContentAsync(roomId, file, ct);
    }

    public async Task<FileContent> MoveFileAsync(Guid roomId, Guid userId, Guid fileId, Guid? targetFolderId, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.EditFiles, ct);
        var file = await FindFileAsync(roomId, fileId, ct);
        var (tree, rootId) = await LoadTreeAsync(roomId, ct);
        var target = ResolveParent(tree, rootId, targetFolderId, "folderId");

        if (target != file.FolderId)
        {
            await EnsureNameIsFreeAsync(target, file.Name, exceptId: file.Id, ct);
            file.FolderId = target;
            Touch(file, userId);
            await SaveAsync(roomId, ct);
            var moved = ToContent(file, tree, rootId);
            await events.FileUpdated(roomId, moved.ToItem());
            return moved;
        }

        return ToContent(file, tree, rootId);
    }

    /// <summary>
    /// Replaces the file's whole text from outside the live editor (e.g. an upload or a client without
    /// real-time support). The collaborative document is reset: everyone with the file open gets
    /// <c>DocReset</c> and reloads it. Normal typing goes through the RoomHub instead.
    /// </summary>
    public async Task<FileContent> UpdateContentAsync(Guid roomId, Guid userId, Guid fileId, string content, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.EditFiles, ct);
        var file = await FindFileAsync(roomId, fileId, ct);
        ValidateContent(content);

        var generation = await documents.ResetAsync(fileId, content, userId, ct);
        await TouchRoomAsync(roomId, ct);

        await db.Entry(file).ReloadAsync(ct);
        var saved = await ContentAsync(roomId, file, ct);
        await events.DocReset(roomId, fileId, generation);
        await events.FileUpdated(roomId, saved.ToItem());
        return saved;
    }

    public async Task DeleteFileAsync(Guid roomId, Guid userId, Guid fileId, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.EditFiles, ct);
        var deleted = await db.RoomFiles.Where(f => f.Id == fileId && f.RoomId == roomId).ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw NotFoundException.For<RoomFile>(fileId);
        await documents.ForgetAsync([fileId]);
        await TouchRoomAsync(roomId, ct);
        await events.FileDeleted(roomId, fileId);
    }

    // ---------------- Helpers ----------------

    private async Task<(FileTree Tree, Guid RootId)> LoadTreeAsync(Guid roomId, CancellationToken ct)
    {
        var folders = await db.RoomFolders
            .Where(f => f.RoomId == roomId)
            .Select(f => new FolderNode(f.Id, f.ParentId, f.Name))
            .ToListAsync(ct);

        var root = folders.SingleOrDefault(f => f.ParentId is null)
                   ?? throw new InvalidOperationException($"Room {roomId} has no root folder.");
        return (new FileTree(folders), root.Id);
    }

    /// <summary>Maps an API parent id (null = top level) to a real folder id in this room.</summary>
    private static Guid ResolveParent(FileTree tree, Guid rootId, Guid? apiParentId, string field)
    {
        if (apiParentId is null)
            return rootId;
        if (apiParentId == rootId || !tree.Contains(apiParentId.Value))
            throw new DomainValidationException(field, "This folder does not exist in the room.");
        return apiParentId.Value;
    }

    private static Guid? ToApiParent(Guid parentId, Guid rootId) => parentId == rootId ? null : parentId;

    /// <summary>A non-root folder of this room, or 404. The root is not addressable through the API.</summary>
    private async Task<RoomFolder> FindFolderAsync(Guid roomId, Guid folderId, CancellationToken ct) =>
        await db.RoomFolders.SingleOrDefaultAsync(f => f.Id == folderId && f.RoomId == roomId && f.ParentId != null, ct)
        ?? throw NotFoundException.For<RoomFolder>(folderId);

    private async Task<RoomFile> FindFileAsync(Guid roomId, Guid fileId, CancellationToken ct) =>
        await db.RoomFiles.SingleOrDefaultAsync(f => f.Id == fileId && f.RoomId == roomId, ct)
        ?? throw NotFoundException.For<RoomFile>(fileId);

    private async Task<FolderItem> FolderItemAsync(Guid roomId, RoomFolder folder, CancellationToken ct)
    {
        var (tree, rootId) = await LoadTreeAsync(roomId, ct);
        return new FolderItem(folder.Id, ToApiParent(folder.ParentId!.Value, rootId), folder.Name, tree.PathOf(folder.Id));
    }

    private async Task<FileContent> ContentAsync(Guid roomId, RoomFile file, CancellationToken ct)
    {
        var (tree, rootId) = await LoadTreeAsync(roomId, ct);
        return ToContent(file, tree, rootId);
    }

    private static FileContent ToContent(RoomFile file, FileTree tree, Guid rootId) =>
        new(file.Id, ToApiParent(file.FolderId, rootId), file.Name, tree.PathOf(file.FolderId, file.Name),
            FileLanguages.MonacoIdFor(file.Name), file.Content, file.UpdatedAt);

    private static void ValidateName(string name)
    {
        if (FileNames.Validate(name) is { } error)
            throw new DomainValidationException("name", error);
    }

    private static void ValidateContent(string content)
    {
        if (content.Length > RoomFile.ContentMaxLength)
            throw new DomainValidationException("content", "A file can be at most 1 MB of text.");
    }

    /// <summary>
    /// A folder cannot contain two items (files or folders) with the same name. The comparison follows
    /// the database collation, so it is case-insensitive: "Main.py" and "main.py" clash, which also
    /// keeps exported archives valid on Windows and macOS.
    /// </summary>
    private async Task EnsureNameIsFreeAsync(Guid folderId, string name, Guid? exceptId, CancellationToken ct)
    {
        var taken =
            await db.RoomFolders.AnyAsync(f => f.ParentId == folderId && f.Name == name && f.Id != exceptId, ct) ||
            await db.RoomFiles.AnyAsync(f => f.FolderId == folderId && f.Name == name && f.Id != exceptId, ct);

        if (taken)
            throw new ConflictException($"An item named '{name}' already exists in this folder.");
    }

    private void Touch(RoomFile file, Guid userId)
    {
        file.UpdatedAt = time.GetUtcNow();
        file.UpdatedById = userId;
    }

    /// <summary>Saves, bumps the room's UpdatedAt ("recently changed" ordering) and turns a lost race into a 409.</summary>
    private async Task SaveAsync(Guid roomId, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
        {
            throw new ConflictException("An item with this name already exists in this folder.");
        }
        await TouchRoomAsync(roomId, ct);
    }

    private Task TouchRoomAsync(Guid roomId, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        return db.Rooms.Where(r => r.Id == roomId).ExecuteUpdateAsync(s => s.SetProperty(r => r.UpdatedAt, now), ct);
    }
}
