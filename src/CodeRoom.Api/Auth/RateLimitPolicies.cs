using System.Threading.RateLimiting;

namespace CodeRoom.Api.Auth;

internal static class RateLimitPolicies
{
    /// <summary>Login and register: limits password guessing per client IP (account lockout covers per-account guessing).</summary>
    public const string Auth = "auth";

    public static IServiceCollection AddCodeRoomRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // The real client IP comes from X-Forwarded-For (ASPNETCORE_FORWARDEDHEADERS_ENABLED behind Nginx).
            // The limit is generous because a whole classroom can share one public IP.
            options.AddPolicy(Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });
}
