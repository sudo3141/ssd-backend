using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodeRoom.Infrastructure.Identity;

public sealed record IssuedRefreshToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>Everything the Api needs to answer a successful register / login / refresh.</summary>
public sealed record AuthResult(User User, IReadOnlyList<string> Roles, AccessToken AccessToken, IssuedRefreshToken RefreshToken);

/// <summary>Register, login, refresh-token rotation and logout.</summary>
public sealed class AuthService(
    UserManager<User> users,
    AppDbContext db,
    TokenService tokens,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider time,
    ILogger<AuthService> logger)
{
    private const string InvalidCredentials = "Invalid email or password.";
    private const string SessionExpired = "Your session has expired. Please log in again.";

    // Two tabs refreshing at the same moment both send the same token; the slower one arrives
    // just after rotation. Within this window that is treated as a race, not as token theft.
    private static readonly TimeSpan RotationGracePeriod = TimeSpan.FromSeconds(30);

    public async Task<AuthResult> RegisterAsync(string email, string password, string displayName, CancellationToken ct)
    {
        var user = new User
        {
            UserName = email.Trim(),
            Email = email.Trim(),
            DisplayName = displayName.Trim(),
            CreatedAt = time.GetUtcNow(),
        };

        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            ThrowFor(result);

        logger.LogInformation("User {UserId} registered", user.Id);
        return await IssueTokensAsync(user, ct);
    }

    public async Task<AuthResult> LoginAsync(string email, string password, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null)
            throw new AuthenticationFailedException(InvalidCredentials);

        if (await users.IsLockedOutAsync(user))
            throw new AuthenticationFailedException("Too many failed attempts. Try again in a few minutes.");

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user); // counts towards the lockout
            throw new AuthenticationFailedException(InvalidCredentials);
        }

        await users.ResetAccessFailedCountAsync(user);
        return await IssueTokensAsync(user, ct);
    }

    /// <summary>Exchanges a refresh token for a new access token and a new (rotated) refresh token.</summary>
    public async Task<AuthResult> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var hash = TokenService.HashRefreshToken(refreshToken);

        var stored = await db.RefreshTokens
            .Include(t => t.User)
            .SingleOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is null || stored.ExpiresAt <= now)
            throw new AuthenticationFailedException(SessionExpired);

        if (stored.RevokedAt is { } revokedAt)
        {
            // An already-rotated token used again long after rotation means it was copied:
            // end every session of this user so the copy becomes useless.
            if (stored.ReplacedByTokenId is not null && now - revokedAt > RotationGracePeriod)
            {
                logger.LogWarning("Refresh token reuse detected for user {UserId}; revoking all sessions", stored.UserId);
                await RevokeAllAsync(stored.UserId, now, ct);
            }

            throw new AuthenticationFailedException(SessionExpired);
        }

        if (await users.IsLockedOutAsync(stored.User))
            throw new AuthenticationFailedException(SessionExpired);

        var result = await IssueTokensAsync(stored.User, ct, replacing: stored);
        return result;
    }

    /// <summary>Revokes the given refresh token. Unknown or already revoked tokens are ignored.</summary>
    public async Task LogoutAsync(string refreshToken, CancellationToken ct)
    {
        var hash = TokenService.HashRefreshToken(refreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null || stored.RevokedAt is not null)
            return;

        stored.RevokedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    private async Task<AuthResult> IssueTokensAsync(User user, CancellationToken ct, RefreshToken? replacing = null)
    {
        var now = time.GetUtcNow();
        var roles = (await users.GetRolesAsync(user)).ToList();

        var value = TokenService.CreateRefreshTokenValue();
        var refresh = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = TokenService.HashRefreshToken(value),
            CreatedAt = now,
            ExpiresAt = now.AddDays(jwtOptions.Value.RefreshTokenDays),
        };
        db.RefreshTokens.Add(refresh);

        if (replacing is not null)
        {
            replacing.RevokedAt = now;
            replacing.ReplacedByTokenId = refresh.Id;
        }

        await db.SaveChangesAsync(ct);

        return new AuthResult(
            user,
            roles,
            tokens.CreateAccessToken(user, roles),
            new IssuedRefreshToken(value, refresh.ExpiresAt));
    }

    private async Task RevokeAllAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTimeOffset?)now), ct);
    }

    /// <summary>Turns Identity errors into 409 (duplicate email) or 400 with errors per field.</summary>
    private static void ThrowFor(IdentityResult result)
    {
        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
            throw new ConflictException("An account with this email already exists.");

        var errors = result.Errors
            .GroupBy(e => e.Code switch
            {
                var c when c.StartsWith("Password", StringComparison.Ordinal) => "password",
                var c when c.Contains("Email", StringComparison.Ordinal) || c.Contains("UserName", StringComparison.Ordinal) => "email",
                _ => "general",
            })
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());

        throw new DomainValidationException(errors);
    }
}
