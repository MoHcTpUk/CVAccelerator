using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>Periodically evicts expired jobs from <see cref="InMemoryJobStore"/>.</summary>
public sealed partial class JobStoreCleanupService(
    InMemoryJobStore store,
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
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Evicted {Count} expired job(s)")]
    private partial void LogEvicted(int count);
}
