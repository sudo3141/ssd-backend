using CodeRoom.Api.Contracts;
using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
[Produces("application/json")]
public sealed class UsersController(UserManager<User> users) : ControllerBase
{
    /// <summary>The logged-in user's profile.</summary>
    [HttpGet("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserResponse>> Me()
    {
        var userId = User.FindFirst(AuthClaimTypes.UserId)?.Value;
        var user = userId is null ? null : await users.FindByIdAsync(userId);

        // A valid token for an account that has since been deleted.
        if (user is null)
            throw new AuthenticationFailedException("Your account no longer exists.");

        var roles = (await users.GetRolesAsync(user)).ToList();
        return Ok(UserResponse.From(user, roles));
    }
}
