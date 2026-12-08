using CodeRoom.Api.Auth;
using CodeRoom.Api.Contracts;
using CodeRoom.Infrastructure.Rooms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Controllers;

/// <summary>Coding rooms (spec FR8) and their members.</summary>
[ApiController]
[Route("api/rooms")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class RoomsController(RoomService rooms) : ControllerBase
{
    /// <summary>Create a room, empty or from a starter template. The caller becomes its Owner.</summary>
    [HttpPost]
    [ProducesResponseType<RoomSummary>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RoomSummary>> Create(CreateRoomRequest request, CancellationToken ct)
    {
        var room = await rooms.CreateAsync(User.GetUserId(),
            new CreateRoomCommand(request.Name, request.Description, request.Visibility, request.LanguageKey, request.TemplateId), ct);
        return CreatedAtAction(nameof(Get), new { roomId = room.Id }, room);
    }

    /// <summary>Rooms the caller is a member of, most recently changed first.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<RoomSummary>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<RoomSummary>>> ListMine(CancellationToken ct) =>
        Ok(await rooms.ListMineAsync(User.GetUserId(), ct));

    /// <summary>One room. Private rooms are only visible to their members (404 otherwise).</summary>
    [HttpGet("{roomId:guid}")]
    [ProducesResponseType<RoomSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoomSummary>> Get(Guid roomId, CancellationToken ct) =>
        Ok(await rooms.GetAsync(roomId, User.GetUserId(), ct));

    /// <summary>Change the room's settings (Owner only). Only the properties sent are changed.</summary>
    [HttpPatch("{roomId:guid}")]
    [ProducesResponseType<RoomSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoomSummary>> Update(Guid roomId, UpdateRoomRequest request, CancellationToken ct) =>
        Ok(await rooms.UpdateAsync(roomId, User.GetUserId(),
            new UpdateRoomCommand(request.Name, request.Description, request.Visibility, request.LanguageKey), ct));

    /// <summary>Delete the room with all its files (Owner only).</summary>
    [HttpDelete("{roomId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid roomId, CancellationToken ct)
    {
        await rooms.DeleteAsync(roomId, User.GetUserId(), ct);
        return NoContent();
    }

    /// <summary>The room's members: Owner first, then Editors, then Viewers.</summary>
    [HttpGet("{roomId:guid}/members")]
    [ProducesResponseType<IReadOnlyList<RoomMemberInfo>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<RoomMemberInfo>>> Members(Guid roomId, CancellationToken ct) =>
        Ok(await rooms.ListMembersAsync(roomId, User.GetUserId(), ct));
}
