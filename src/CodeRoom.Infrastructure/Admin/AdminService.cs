using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Collaboration;
using CodeRoom.Infrastructure.Persistence;
using CodeRoom.Infrastructure.Rooms;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CodeRoom.Infrastructure.Admin;

public sealed record AdminCounts(int Users, int Admins, int Rooms, int PublicRooms, int Files, int Languages, int Templates);

public sealed record AdminUserRow(
    Guid Id, string Email, string DisplayName, bool EmailConfirmed, bool IsAdmin, bool IsLocked,
    int OwnedRooms, DateTimeOffset CreatedAt);

public sealed record AdminRoomRow(
    Guid Id, string Name, RoomVisibility Visibility, string? Language, Guid OwnerId, string OwnerName,
    int Members, int Files, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>
/// Data access for the CMS (admin area). Callers must already have checked that the current user is an
/// administrator: nothing here checks room roles. Room changes are still broadcast to connected clients (FR3).
/// </summary>
public sealed class AdminService(
    AppDbContext db,
    UserManager<User> users,
    CollaborativeDocumentStore documents,
    IRoomEvents events,
    TimeProvider time,
    ILogger<AdminService> logger)
{
    public const int PageSize = 50;

    public async Task<AdminCounts> CountsAsync(CancellationToken ct = default)
    {
        var adminRoleId = await db.Roles.Where(r => r.Name == Roles.Admin).Select(r => r.Id).SingleOrDefaultAsync(ct);
        return new AdminCounts(
            await db.Users.CountAsync(ct),
            await db.UserRoles.CountAsync(ur => ur.RoleId == adminRoleId, ct),
            await db.Rooms.CountAsync(ct),
            await db.Rooms.CountAsync(r => r.Visibility == RoomVisibility.Public, ct),
            await db.RoomFiles.CountAsync(ct),
            await db.Languages.CountAsync(ct),
            await db.Templates.CountAsync(ct));
    }

    // ---------------------------------------------------------------- Users

    public async Task<IReadOnlyList<AdminUserRow>> ListUsersAsync(string? search, CancellationToken ct = default)
    {
        var adminRoleId = await db.Roles.Where(r => r.Name == Roles.Admin).Select(r => r.Id).SingleOrDefaultAsync(ct);
        var now = time.GetUtcNow();

        var query = db.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u => u.Email!.Contains(term) || u.DisplayName.Contains(term));
        }

        return await query
            .OrderByDescending(u => u.CreatedAt)
            .Take(PageSize)
            .Select(u => new AdminUserRow(
                u.Id,
                u.Email ?? "",
                u.DisplayName,
                u.EmailConfirmed,
                db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == adminRoleId),
                u.LockoutEnd != null && u.LockoutEnd > now,
                db.Rooms.Count(r => r.OwnerId == u.Id),
                u.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<User> GetUserAsync(Guid id) =>
        await users.FindByIdAsync(id.ToString()) ?? throw NotFoundException.For<User>(id);

    public Task<int> CountOwnedRoomsAsync(Guid userId, CancellationToken ct = default) =>
        db.Rooms.CountAsync(r => r.OwnerId == userId, ct);

    public async Task UpdateUserAsync(Guid id, string displayName, bool emailConfirmed)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new DomainValidationException("displayName", "Display name cannot be empty.");
        if (displayName.Trim().Length > User.DisplayNameMaxLength)
            throw new DomainValidationException("displayName", $"Display name can have at most {User.DisplayNameMaxLength} characters.");

        var user = await GetUserAsync(id);
        user.DisplayName = displayName.Trim();
        user.EmailConfirmed = emailConfirmed;
        ThrowIfFailed(await users.UpdateAsync(user));
    }

    /// <summary>Grants or removes the Admin role. Administrators cannot demote themselves (no lock-out by accident).</summary>
    public async Task SetAdminAsync(Guid id, bool isAdmin, Guid actingAdminId)
    {
        if (!isAdmin && id == actingAdminId)
            throw new ConflictException("You cannot remove your own administrator role.");

        var user = await GetUserAsync(id);
        var current = await users.IsInRoleAsync(user, Roles.Admin);
        if (current == isAdmin)
            return;

        ThrowIfFailed(isAdmin
            ? await users.AddToRoleAsync(user, Roles.Admin)
            : await users.RemoveFromRoleAsync(user, Roles.Admin));
        await RevokeSessionsAsync(id); // the role is baked into issued access tokens; force a fresh login
        logger.LogInformation("Admin {AdminId} set Admin={IsAdmin} for user {UserId}", actingAdminId, isAdmin, id);
    }

    /// <summary>Blocks (or unblocks) logging in. Blocking also ends the user's sessions.</summary>
    public async Task SetLockedAsync(Guid id, bool locked, Guid actingAdminId)
    {
        if (locked && id == actingAdminId)
            throw new ConflictException("You cannot block your own account.");

        var user = await GetUserAsync(id);
        ThrowIfFailed(await users.SetLockoutEndDateAsync(user, locked ? DateTimeOffset.MaxValue : null));
        if (locked)
            await RevokeSessionsAsync(id);
        else
            await users.ResetAccessFailedCountAsync(user);
        logger.LogInformation("Admin {AdminId} set Locked={Locked} for user {UserId}", actingAdminId, locked, id);
    }

    /// <summary>Deletes the account together with every room it owns.</summary>
    public async Task DeleteUserAsync(Guid id, Guid actingAdminId, CancellationToken ct = default)
    {
        if (id == actingAdminId)
            throw new ConflictException("You cannot delete your own account from the CMS.");

        var user = await GetUserAsync(id);

        // Room.Owner is ON DELETE RESTRICT, so owned rooms must go first.
        var ownedRooms = await db.Rooms.Where(r => r.OwnerId == id).Select(r => r.Id).ToListAsync(ct);
        foreach (var roomId in ownedRooms)
            await DeleteRoomAsync(roomId, ct);

        ThrowIfFailed(await users.DeleteAsync(user));
        logger.LogInformation("Admin {AdminId} deleted user {UserId} and {RoomCount} rooms", actingAdminId, id, ownedRooms.Count);
    }

    private Task RevokeSessionsAsync(Guid userId)
    {
        var now = time.GetUtcNow();
        return db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));
    }

    // ---------------------------------------------------------------- Rooms

    public Task<List<AdminRoomRow>> ListRoomsAsync(string? search, CancellationToken ct = default)
    {
        var query = db.Rooms.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(r => r.Name.Contains(term) || r.Owner.DisplayName.Contains(term) || r.Owner.Email!.Contains(term));
        }

        return query
            .OrderByDescending(r => r.UpdatedAt)
            .Take(PageSize)
            .Select(r => new AdminRoomRow(
                r.Id, r.Name, r.Visibility, r.Language == null ? null : r.Language.Name,
                r.OwnerId, r.Owner.DisplayName, r.Members.Count, r.Files.Count, r.CreatedAt, r.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task<Room> GetRoomAsync(Guid id, CancellationToken ct = default) =>
        await db.Rooms
            .Include(r => r.Owner)
            .Include(r => r.Members).ThenInclude(m => m.User)
            .AsSplitQuery()
            .SingleOrDefaultAsync(r => r.Id == id, ct)
        ?? throw NotFoundException.For<Room>(id);

    public async Task UpdateRoomAsync(Guid id, string name, string? description, RoomVisibility visibility, int? languageId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainValidationException("name", "Room name cannot be empty.");

        var room = await db.Rooms.Include(r => r.Language).SingleOrDefaultAsync(r => r.Id == id, ct)
            ?? throw NotFoundException.For<Room>(id);

        room.Name = name.Trim();
        room.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        room.Visibility = visibility;
        room.LanguageId = languageId;
        room.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);

        // Reload the language so the broadcast carries it.
        var language = languageId is null ? null : await db.Languages.AsNoTracking().SingleOrDefaultAsync(l => l.Id == languageId, ct);
        await events.RoomUpdated(id, new RoomSettings(room.Id, room.Name, room.Description, room.Visibility,
            language is null ? null : new LanguageInfo(language.Id, language.Key, language.Name, language.MonacoId, language.FileExtension)));
    }

    /// <summary>Deletes the room (members, folders and files cascade) and tells everyone inside it.</summary>
    public async Task DeleteRoomAsync(Guid id, CancellationToken ct = default)
    {
        var deleted = await db.Rooms.Where(r => r.Id == id).ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw NotFoundException.For<Room>(id);
        await documents.ForgetRoomAsync(id);
        await events.RoomDeleted(id);
    }

    // ---------------------------------------------------------------- Languages

    public Task<List<Language>> ListLanguagesAsync(CancellationToken ct = default) =>
        db.Languages.AsNoTracking().Include(l => l.Templates).OrderBy(l => l.Name).ToListAsync(ct);

    public async Task<Language> GetLanguageAsync(int id, CancellationToken ct = default) =>
        await db.Languages.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id, ct)
        ?? throw NotFoundException.For<Language>(id);

    /// <summary>Creates (id null) or updates a language. Returns its id.</summary>
    public async Task<int> SaveLanguageAsync(int? id, string key, string name, string monacoId, string fileExtension,
        CancellationToken ct = default)
    {
        key = key.Trim().ToLowerInvariant();
        fileExtension = fileExtension.Trim().ToLowerInvariant();
        if (!fileExtension.StartsWith('.'))
            fileExtension = "." + fileExtension;

        if (await db.Languages.AnyAsync(l => l.Key == key && l.Id != id, ct))
            throw new DomainValidationException("key", $"Another language already uses the key '{key}'.");

        Language language;
        if (id is null)
        {
            language = new Language();
            db.Languages.Add(language);
        }
        else
        {
            language = await db.Languages.SingleOrDefaultAsync(l => l.Id == id, ct) ?? throw NotFoundException.For<Language>(id);
        }

        language.Key = key;
        language.Name = name.Trim();
        language.MonacoId = monacoId.Trim();
        language.FileExtension = fileExtension;
        await db.SaveChangesAsync(ct);
        return language.Id;
    }

    /// <summary>Rooms using the language fall back to "no language"; languages that still have templates cannot be deleted.</summary>
    public async Task DeleteLanguageAsync(int id, CancellationToken ct = default)
    {
        if (await db.Templates.AnyAsync(t => t.LanguageId == id, ct))
            throw new ConflictException("Delete or move this language's templates first.");

        if (await db.Languages.Where(l => l.Id == id).ExecuteDeleteAsync(ct) == 0)
            throw NotFoundException.For<Language>(id);
    }

    // ---------------------------------------------------------------- Templates

    public Task<List<Template>> ListTemplatesAsync(CancellationToken ct = default) =>
        db.Templates.AsNoTracking()
            .Include(t => t.Language)
            .Include(t => t.Files)
            .AsSplitQuery()
            .OrderBy(t => t.Language.Name).ThenBy(t => t.Name)
            .ToListAsync(ct);

    public async Task<Template> GetTemplateAsync(int id, CancellationToken ct = default) =>
        await db.Templates.AsNoTracking()
            .Include(t => t.Language)
            .Include(t => t.Files.OrderBy(f => f.Path))
            .AsSplitQuery()
            .SingleOrDefaultAsync(t => t.Id == id, ct)
        ?? throw NotFoundException.For<Template>(id);

    public async Task<int> SaveTemplateAsync(int? id, int languageId, string name, string? description, CancellationToken ct = default)
    {
        if (!await db.Languages.AnyAsync(l => l.Id == languageId, ct))
            throw new DomainValidationException("languageId", "Choose a language.");

        Template template;
        if (id is null)
        {
            template = new Template();
            db.Templates.Add(template);
        }
        else
        {
            template = await db.Templates.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw NotFoundException.For<Template>(id);
        }

        template.LanguageId = languageId;
        template.Name = name.Trim();
        template.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        await db.SaveChangesAsync(ct);
        return template.Id;
    }

    public async Task DeleteTemplateAsync(int id, CancellationToken ct = default)
    {
        if (await db.Templates.Where(t => t.Id == id).ExecuteDeleteAsync(ct) == 0)
            throw NotFoundException.For<Template>(id);
    }

    public async Task<TemplateFile> GetTemplateFileAsync(int templateId, int fileId, CancellationToken ct = default) =>
        await db.TemplateFiles.AsNoTracking().SingleOrDefaultAsync(f => f.Id == fileId && f.TemplateId == templateId, ct)
        ?? throw NotFoundException.For<TemplateFile>(fileId);

    /// <summary>Creates (fileId null) or updates a file of a template. The path uses "/" separators, e.g. "src/main.py".</summary>
    public async Task SaveTemplateFileAsync(int templateId, int? fileId, string path, string? content, CancellationToken ct = default)
    {
        path = NormalizeTemplatePath(path);

        if (!await db.Templates.AnyAsync(t => t.Id == templateId, ct))
            throw NotFoundException.For<Template>(templateId);
        if (await db.TemplateFiles.AnyAsync(f => f.TemplateId == templateId && f.Path == path && f.Id != fileId, ct))
            throw new DomainValidationException("path", $"The template already has a file at '{path}'.");

        TemplateFile file;
        if (fileId is null)
        {
            file = new TemplateFile { TemplateId = templateId };
            db.TemplateFiles.Add(file);
        }
        else
        {
            file = await db.TemplateFiles.SingleOrDefaultAsync(f => f.Id == fileId && f.TemplateId == templateId, ct)
                ?? throw NotFoundException.For<TemplateFile>(fileId);
        }

        file.Path = path;
        file.Content = content ?? "";
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteTemplateFileAsync(int templateId, int fileId, CancellationToken ct = default)
    {
        if (await db.TemplateFiles.Where(f => f.Id == fileId && f.TemplateId == templateId).ExecuteDeleteAsync(ct) == 0)
            throw NotFoundException.For<TemplateFile>(fileId);
    }

    /// <summary>Checks each path segment with the same rules as room file names, so a template always produces a valid tree.</summary>
    private static string NormalizeTemplatePath(string path)
    {
        var segments = (path ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 0)
            throw new DomainValidationException("path", "Path cannot be empty.");

        foreach (var segment in segments)
        {
            if (Domain.Rooms.FileNames.Validate(segment) is { } error)
                throw new DomainValidationException("path", $"'{segment}': {error}");
        }

        return string.Join('/', segments);
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new ConflictException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
