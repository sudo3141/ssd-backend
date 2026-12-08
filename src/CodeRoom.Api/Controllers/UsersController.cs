using CodeRoom.Api.Auth;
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
        var user = await CurrentUserAsync();
        var roles = (await users.GetRolesAsync(user)).ToList();
        return Ok(UserResponse.From(user, roles));
    }

    /// <summary>Update the logged-in user's profile (display name).</summary>
    [HttpPatch("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserResponse>> UpdateMe(UpdateProfileRequest request)
    {
        var user = await CurrentUserAsync();
        user.DisplayName = request.DisplayName.Trim();

        var result = await users.UpdateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));

        var roles = (await users.GetRolesAsync(user)).ToList();
        return Ok(UserResponse.From(user, roles));
    }

    private async Task<User> CurrentUserAsync() =>
        await users.FindByIdAsync(User.GetUserId().ToString())
        // A valid token for an account that has since been deleted.
        ?? throw new AuthenticationFailedException("Your account no longer exists.");
}
