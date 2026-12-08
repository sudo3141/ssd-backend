using System.Security.Claims;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Identity;

namespace CodeRoom.Api.Auth;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The logged-in user's id from the access token's "sub" claim.</summary>
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(AuthClaimTypes.UserId)?.Value, out var id)
            ? id
            : throw new AuthenticationFailedException("You are not logged in.");
}
