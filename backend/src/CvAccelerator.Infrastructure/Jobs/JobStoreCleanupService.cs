using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>Periodically evicts expired jobs from <see cref="InMemoryJobStore"/> and <see cref="PersistentJobStore"/>.</summary>
public sealed partial class JobStoreCleanupService(
    InMemoryJobStore store,
    PersistentJobStore persistentStore,
    IOptions<JobsOptions> options,
    TimeProvider timeProvider,
    ILogger<JobStoreCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.CleanupInterval, timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                var evicted = store.EvictExpired();
                if (evicted > 0)
                    LogEvicted(evicted);
                try
                {
                    var deleted = await persistentStore.DeleteExpiredAsync(stoppingToken).ConfigureAwait(false);
                    if (deleted > 0)
                        LogDeleted(deleted);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogDeleteFailed(ex);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Evicted {Count} expired job(s)")]
    private partial void LogEvicted(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} expired saved job(s)")]
    private partial void LogDeleted(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to delete expired saved jobs")]
    private partial void LogDeleteFailed(Exception ex);
}
