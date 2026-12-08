using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;

namespace CodeRoom.Tests;

public class RoomPermissionsTests
{
    [Theory]
    [InlineData(RoomRole.Owner, RoomVisibility.Private, RoomRole.Owner)]
    [InlineData(RoomRole.Viewer, RoomVisibility.Private, RoomRole.Viewer)]
    [InlineData(RoomRole.Editor, RoomVisibility.Public, RoomRole.Editor)]
    public void Members_keep_their_role_whatever_the_visibility(RoomRole membership, RoomVisibility visibility, RoomRole expected) =>
        Assert.Equal(expected, RoomPermissions.EffectiveRole(membership, visibility));

    [Fact]
    public void Non_members_of_a_public_room_are_viewers() =>
        Assert.Equal(RoomRole.Viewer, RoomPermissions.EffectiveRole(null, RoomVisibility.Public));

    [Fact]
    public void Non_members_of_a_private_room_have_no_access() =>
        Assert.Null(RoomPermissions.EffectiveRole(null, RoomVisibility.Private));

    [Theory]
    // Viewers: read only
    [InlineData(RoomRole.Viewer, RoomPermission.View, true)]
    [InlineData(RoomRole.Viewer, RoomPermission.EditFiles, false)]
    [InlineData(RoomRole.Viewer, RoomPermission.ManageSnapshots, false)]
    [InlineData(RoomRole.Viewer, RoomPermission.ManageSettings, false)]
    [InlineData(RoomRole.Viewer, RoomPermission.ManageMembers, false)]
    [InlineData(RoomRole.Viewer, RoomPermission.DeleteRoom, false)]
    // Editors: files and snapshots, not the room itself
    [InlineData(RoomRole.Editor, RoomPermission.View, true)]
    [InlineData(RoomRole.Editor, RoomPermission.EditFiles, true)]
    [InlineData(RoomRole.Editor, RoomPermission.ManageSnapshots, true)]
    [InlineData(RoomRole.Editor, RoomPermission.ManageSettings, false)]
    [InlineData(RoomRole.Editor, RoomPermission.ManageMembers, false)]
    [InlineData(RoomRole.Editor, RoomPermission.DeleteRoom, false)]
    // Owners: everything
    [InlineData(RoomRole.Owner, RoomPermission.View, true)]
    [InlineData(RoomRole.Owner, RoomPermission.EditFiles, true)]
    [InlineData(RoomRole.Owner, RoomPermission.ManageSnapshots, true)]
    [InlineData(RoomRole.Owner, RoomPermission.ManageSettings, true)]
    [InlineData(RoomRole.Owner, RoomPermission.ManageMembers, true)]
    [InlineData(RoomRole.Owner, RoomPermission.DeleteRoom, true)]
    public void Role_matrix(RoomRole role, RoomPermission permission, bool allowed) =>
        Assert.Equal(allowed, RoomPermissions.Allows(role, permission));

    [Theory]
    [MemberData(nameof(AllPermissions))]
    public void No_role_allows_nothing(RoomPermission permission) =>
        Assert.False(RoomPermissions.Allows(null, permission));

    public static TheoryData<RoomPermission> AllPermissions() => new(Enum.GetValues<RoomPermission>());
}
