using CodeRoom.Domain.Exceptions;
using Microsoft.AspNetCore.SignalR;

namespace CodeRoom.Api.Hubs;

/// <summary>
/// Hub methods report expected failures (room not found, not allowed, ...) with their message, like the
/// REST API's ProblemDetails. Anything else stays a generic "An unexpected error occurred".
/// </summary>
public sealed class DomainExceptionHubFilter(ILogger<DomainExceptionHubFilter> logger) : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        try
        {
            return await next(invocationContext);
        }
        catch (DomainException e)
        {
            throw new HubException(e.Message);
        }
        catch (Exception e) when (e is not HubException)
        {
            logger.LogError(e, "Hub method {Method} failed", invocationContext.HubMethodName);
            throw;
        }
    }
}
