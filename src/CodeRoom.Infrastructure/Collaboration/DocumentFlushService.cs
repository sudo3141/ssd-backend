using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CodeRoom.Infrastructure.Collaboration;

/// <summary>Saves collaborative edits to the database every couple of seconds, and once more on shutdown.</summary>
internal sealed class DocumentFlushService(CollaborativeDocumentStore store, ILogger<DocumentFlushService> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await store.FlushAllAsync(stoppingToken);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // Unsaved updates stay in memory and are retried on the next tick.
                    logger.LogError(e, "Saving collaborative documents failed");
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await store.FlushAllAsync(CancellationToken.None); // keep the last edits on deploy / restart
    }
}
