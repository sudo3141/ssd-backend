using System.ComponentModel.DataAnnotations;
using CodeRoom.Domain.Entities;
using CodeRoom.Infrastructure.Identity;

namespace CodeRoom.Api.Contracts;

// Requests are classes with properties (not positional records) so validation errors are keyed
// by the camelCase JSON names (errors.password, errors.displayName) like the rest of the API.

public sealed class RegisterRequest
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [MaxLength(256, ErrorMessage = "Email must be at most 256 characters.")]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [MinLength(8, ErrorMessage = "Password must be at least 8 characters.")]
    [MaxLength(128, ErrorMessage = "Password must be at most 128 characters.")]
    public string Password { get; init; } = string.Empty;

    [Required(ErrorMessage = "Display name is required.")]
    [MinLength(2, ErrorMessage = "Display name must be at least 2 characters.")]
    [MaxLength(User.DisplayNameMaxLength, ErrorMessage = "Display name must be at most 50 characters.")]
    public string DisplayName { get; init; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [MaxLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [MaxLength(128)]
    public string Password { get; init; } = string.Empty;
}

public sealed record UserResponse(Guid Id, string Email, string DisplayName, string? AvatarUrl, IReadOnlyList<string> Roles)
{
    public static UserResponse From(User user, IReadOnlyList<string> roles) =>
        new(user.Id, user.Email ?? string.Empty, user.DisplayName, user.AvatarUrl, roles);
}

/// <summary>
/// Returned by register, login and refresh. The refresh token is NOT in the body:
/// it is set as an httpOnly cookie so JavaScript can never read it.
/// </summary>
public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt, UserResponse User)
{
    public static AuthResponse From(AuthResult result) =>
        new(result.AccessToken.Token, result.AccessToken.ExpiresAt, UserResponse.From(result.User, result.Roles));
}
