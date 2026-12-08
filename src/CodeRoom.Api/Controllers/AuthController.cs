using CodeRoom.Api.Auth;
using CodeRoom.Api.Contracts;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CodeRoom.Api.Controllers;

[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    /// <summary>Creates an account and logs it in.</summary>
    [HttpPost("register")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct)
    {
        var result = await auth.RegisterAsync(request.Email, request.Password, request.DisplayName, ct);
        RefreshTokenCookie.Write(Response, result.RefreshToken.Token, result.RefreshToken.ExpiresAt);
        return Created("/api/users/me", AuthResponse.From(result));
    }

    /// <summary>Logs in with email and password.</summary>
    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await auth.LoginAsync(request.Email, request.Password, ct);
        RefreshTokenCookie.Write(Response, result.RefreshToken.Token, result.RefreshToken.ExpiresAt);
        return Ok(AuthResponse.From(result));
    }

    /// <summary>
    /// Uses the refresh-token cookie to get a new access token (and a rotated cookie).
    /// The frontend calls this on page load and shortly before the access token expires.
    /// </summary>
    [HttpPost("refresh")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken ct)
    {
        var token = RefreshTokenCookie.Read(Request)
                    ?? throw new AuthenticationFailedException("You are not logged in.");

        // On failure the cookie is deliberately left alone: when two tabs refresh at once, the slower
        // one fails, and deleting the cookie there would wipe the new one the faster tab just received.
        var result = await auth.RefreshAsync(token, ct);
        RefreshTokenCookie.Write(Response, result.RefreshToken.Token, result.RefreshToken.ExpiresAt);
        return Ok(AuthResponse.From(result));
    }

    /// <summary>Ends the current session. Always succeeds.</summary>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (RefreshTokenCookie.Read(Request) is { } token)
            await auth.LogoutAsync(token, ct);

        RefreshTokenCookie.Delete(Response);
        return NoContent();
    }
}
