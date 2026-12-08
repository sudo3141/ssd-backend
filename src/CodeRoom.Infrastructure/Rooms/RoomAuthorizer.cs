using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodeRoom.Infrastructure.Rooms;

/// <summary>
/// The one place that decides whether a user may do something in a room. Used by every room
/// endpoint and (later) every hub method, with the rules from <see cref="RoomPermissions"/>.
/// </summary>
public sealed class RoomAuthorizer(AppDbContext db)
{
    /// <summary>
    /// Returns the user's effective role in the room, or throws:
    /// 404 if the room does not exist or is private and the user is not a member (so private rooms
    /// are not revealed), 403 if the user can see the room but their role is too low.
    /// </summary>
    public async Task<RoomRole> RequireAsync(Guid roomId, Guid userId, RoomPermission permission, CancellationToken ct = default)
    {
        var room = await db.Rooms
            .Where(r => r.Id == roomId)
            .Select(r => new
            {
                r.Visibility,
                MemberRole = r.Members.Where(m => m.UserId == userId).Select(m => (RoomRole?)m.Role).FirstOrDefault(),
            })
            .SingleOrDefaultAsync(ct);

        var role = room is null ? null : RoomPermissions.EffectiveRole(room.MemberRole, room.Visibility);
        if (role is null)
            throw NotFoundException.For<Room>(roomId);

        if (!RoomPermissions.Allows(role, permission))
            throw new ForbiddenException(DeniedMessage(permission));

        return role.Value;
    }

    private static string DeniedMessage(RoomPermission permission) => permission switch
    {
        RoomPermission.EditFiles => "Only the room's Owner and Editors can change files.",
        RoomPermission.ManageSnapshots => "Only the room's Owner and Editors can save or restore snapshots.",
        RoomPermission.ManageSettings => "Only the room's Owner can change its settings.",
        RoomPermission.ManageMembers => "Only the room's Owner can manage members.",
        RoomPermission.DeleteRoom => "Only the room's Owner can delete it.",
        _ => "You do not have permission to perform this action.",
    };
}
