using CodeRoom.Domain.Entities;

namespace CodeRoom.Domain.Authorization;

/// <summary>Everything a user can try to do inside a room.</summary>
public enum RoomPermission
{
    /// <summary>Open the room: settings, file tree, file contents, members, live session.</summary>
    View,

    /// <summary>Change file contents and the file tree (create / rename / move / delete).</summary>
    EditFiles,

    /// <summary>Save and restore snapshots.</summary>
    ManageSnapshots,

    /// <summary>Rename the room, change its language, description or visibility.</summary>
    ManageSettings,

    /// <summary>Invite people, change roles, remove members, approve access requests.</summary>
    ManageMembers,

    /// <summary>Delete the room.</summary>
    DeleteRoom,
}

/// <summary>
/// The single source of truth for room-level authorization (spec FR12). Pure functions, so the
/// REST endpoints and the real-time hub apply exactly the same rules, and they are unit-tested.
/// </summary>
public static class RoomPermissions
{
    /// <summary>
    /// The role a user effectively has in a room: their membership role, or Viewer for a
    /// non-member of a public room, or null (no access at all) for a non-member of a private room.
    /// </summary>
    public static RoomRole? EffectiveRole(RoomRole? membershipRole, RoomVisibility visibility) =>
        membershipRole ?? (visibility == RoomVisibility.Public ? RoomRole.Viewer : null);

    /// <summary>The minimum room role needed for a permission.</summary>
    public static RoomRole MinimumRole(RoomPermission permission) => permission switch
    {
        RoomPermission.View => RoomRole.Viewer,
        RoomPermission.EditFiles => RoomRole.Editor,
        RoomPermission.ManageSnapshots => RoomRole.Editor,
        RoomPermission.ManageSettings => RoomRole.Owner,
        RoomPermission.ManageMembers => RoomRole.Owner,
        RoomPermission.DeleteRoom => RoomRole.Owner,
        _ => throw new ArgumentOutOfRangeException(nameof(permission), permission, null),
    };

    public static bool Allows(RoomRole? role, RoomPermission permission) =>
        role is not null && role.Value >= MinimumRole(permission);
}
