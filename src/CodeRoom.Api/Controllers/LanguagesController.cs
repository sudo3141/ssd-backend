using CodeRoom.Infrastructure.Rooms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Controllers;

[ApiController]
[Route("api/languages")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class LanguagesController(RoomService rooms) : ControllerBase
{
    /// <summary>Supported languages with their starter templates (for the "Create room" dialog).</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<LanguageWithTemplates>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LanguageWithTemplates>>> List(CancellationToken ct) =>
        Ok(await rooms.ListLanguagesAsync(ct));
}
