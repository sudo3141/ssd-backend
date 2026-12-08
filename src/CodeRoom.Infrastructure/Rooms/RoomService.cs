using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Domain.Rooms;
using CodeRoom.Infrastructure.Collaboration;
using CodeRoom.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodeRoom.Infrastructure.Rooms;

/// <summary>Rooms: create (empty or from a template), list, read, update settings, delete; members list.</summary>
public sealed class RoomService(
    AppDbContext db,
    RoomAuthorizer authorizer,
    CollaborativeDocumentStore documents,
    IRoomEvents events,
    TimeProvider time)
{
    public async Task<RoomSummary> CreateAsync(Guid userId, CreateRoomCommand command, CancellationToken ct = default)
    {
        var language = await FindLanguageAsync(command.LanguageKey, ct);

        Template? template = null;
        if (command.TemplateId is { } templateId)
        {
            template = await db.Templates.Include(t => t.Files).SingleOrDefaultAsync(t => t.Id == templateId, ct)
                       ?? throw new DomainValidationException("templateId", "This template does not exist.");
        }

        var now = time.GetUtcNow();
        var room = new Room
        {
            Id = Guid.CreateVersion7(),
            Name = command.Name.Trim(),
            Description = NullIfEmpty(command.Description),
            Visibility = command.Visibility,
            // A template implies its language unless another one was chosen explicitly.
            LanguageId = language?.Id ?? template?.LanguageId,
            OwnerId = userId,
            CreatedAt = now,
            UpdatedAt = now,
        };
        room.Members.Add(new RoomMember { UserId = userId, Role = RoomRole.Owner, JoinedAt = now });

        var root = new RoomFolder { Id = Guid.CreateVersion7(), RoomId = room.Id, Name = string.Empty, CreatedAt = now };
        room.Folders.Add(root);

        if (template is not null)
            AddTemplateFiles(room, root, template, userId, now);

        db.Rooms.Add(room);
        await db.SaveChangesAsync(ct);

        return await GetAsync(room.Id, userId, ct);
    }

    /// <summary>Rooms the user is a member of, most recently changed first.</summary>
    public async Task<IReadOnlyList<RoomSummary>> ListMineAsync(Guid userId, CancellationToken ct = default) =>
        await ToSummaries(
                db.Rooms.Where(r => r.Members.Any(m => m.UserId == userId)).OrderByDescending(r => r.UpdatedAt),
                userId)
            .ToListAsync(ct);

    public async Task<RoomSummary> GetAsync(Guid roomId, Guid userId, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.View, ct);
        return await ToSummaries(db.Rooms.Where(r => r.Id == roomId), userId).SingleAsync(ct);
    }

    public async Task<RoomSummary> UpdateAsync(Guid roomId, Guid userId, UpdateRoomCommand command, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.ManageSettings, ct);
        var room = await db.Rooms.SingleAsync(r => r.Id == roomId, ct);

        if (command.Name is not null)
        {
            if (string.IsNullOrWhiteSpace(command.Name))
                throw new DomainValidationException("name", "Room name cannot be empty.");
            room.Name = command.Name.Trim();
        }
        if (command.Description is not null)
            room.Description = NullIfEmpty(command.Description);
        if (command.Visibility is { } visibility)
            room.Visibility = visibility;
        if (command.LanguageKey is not null)
            room.LanguageId = (await FindLanguageAsync(command.LanguageKey, ct))?.Id;

        room.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);

        var summary = await GetAsync(roomId, userId, ct);
        await events.RoomUpdated(roomId, RoomSettings.From(summary));
        return summary;
    }

    /// <summary>Deletes the room; members, folders and files go with it (database cascades).</summary>
    public async Task DeleteAsync(Guid roomId, Guid userId, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.DeleteRoom, ct);
        await db.Rooms.Where(r => r.Id == roomId).ExecuteDeleteAsync(ct);
        await documents.ForgetRoomAsync(roomId);
        await events.RoomDeleted(roomId);
    }

    public async Task<IReadOnlyList<RoomMemberInfo>> ListMembersAsync(Guid roomId, Guid userId, CancellationToken ct = default)
    {
        await authorizer.RequireAsync(roomId, userId, RoomPermission.View, ct);

        var members = await db.RoomMembers
            .Where(m => m.RoomId == roomId)
            .Select(m => new RoomMemberInfo(
                m.UserId, m.User.DisplayName, m.User.Email ?? string.Empty, m.User.AvatarUrl, m.Role, m.JoinedAt))
            .ToListAsync(ct);

        // Owner first, then Editors, then Viewers; alphabetical inside each role.
        return members
            .OrderByDescending(m => m.Role)
            .ThenBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<LanguageWithTemplates>> ListLanguagesAsync(CancellationToken ct = default)
    {
        var languages = await db.Languages
            .Include(l => l.Templates).ThenInclude(t => t.Files)
            .AsSplitQuery()
            .OrderBy(l => l.Name)
            .ToListAsync(ct);

        return languages
            .Select(l => new LanguageWithTemplates(
                l.Id, l.Key, l.Name, l.MonacoId, l.FileExtension,
                l.Templates
                    .OrderBy(t => t.Id)
                    .Select(t => new TemplateInfo(t.Id, t.Name, t.Description, t.Files.Select(f => f.Path).Order().ToList()))
                    .ToList()))
            .ToList();
    }

    /// <summary>Projects rooms to summaries. Filter and sort the rooms before calling this: EF Core cannot
    /// translate a Where / OrderBy applied after the projection into the record.</summary>
    private static IQueryable<RoomSummary> ToSummaries(IQueryable<Room> rooms, Guid userId) =>
        rooms.Select(r => new
            {
                Room = r,
                MemberRole = r.Members.Where(m => m.UserId == userId).Select(m => (RoomRole?)m.Role).FirstOrDefault(),
            })
            .Select(x => new RoomSummary(
                x.Room.Id,
                x.Room.Name,
                x.Room.Description,
                x.Room.Visibility,
                x.Room.Language == null
                    ? null
                    : new LanguageInfo(x.Room.Language.Id, x.Room.Language.Key, x.Room.Language.Name,
                        x.Room.Language.MonacoId, x.Room.Language.FileExtension),
                new RoomOwnerInfo(x.Room.OwnerId, x.Room.Owner.DisplayName),
                x.MemberRole ?? RoomRole.Viewer,
                x.MemberRole != null,
                x.Room.Members.Count,
                x.Room.CreatedAt,
                x.Room.UpdatedAt));

    private async Task<Language?> FindLanguageAsync(string? key, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;

        var trimmed = key.Trim();
        return await db.Languages.SingleOrDefaultAsync(l => l.Key == trimmed, ct)
               ?? throw new DomainValidationException("languageKey", $"Unknown language '{trimmed}'.");
    }

    /// <summary>Copies a template's files into the room, creating the folders in their paths.</summary>
    private static void AddTemplateFiles(Room room, RoomFolder root, Template template, Guid userId, DateTimeOffset now)
    {
        var folders = new Dictionary<string, RoomFolder>(StringComparer.OrdinalIgnoreCase) { [""] = root };

        foreach (var templateFile in template.Files.OrderBy(f => f.Path))
        {
            // Seeded / CMS-managed data; skip anything malformed rather than failing room creation.
            var segments = FileNames.SplitPath(templateFile.Path);
            if (segments is null || segments.Count - 1 > FileTree.MaxDepth)
                continue;

            var parent = root;
            var path = "";
            foreach (var folderName in segments.Take(segments.Count - 1))
            {
                path = path.Length == 0 ? folderName : $"{path}/{folderName}";
                if (!folders.TryGetValue(path, out var folder))
                {
                    folder = new RoomFolder
                    {
                        Id = Guid.CreateVersion7(), RoomId = room.Id, Parent = parent, Name = folderName, CreatedAt = now,
                    };
                    room.Folders.Add(folder);
                    folders[path] = folder;
                }
                parent = folder;
            }

            room.Files.Add(new RoomFile
            {
                Id = Guid.CreateVersion7(),
                RoomId = room.Id,
                Folder = parent,
                Name = segments[^1],
                Content = templateFile.Content,
                CreatedAt = now,
                UpdatedAt = now,
                UpdatedById = userId,
            });
        }
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
