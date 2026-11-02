using CvAccelerator.Core.Applications;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Applications;

/// <summary>
/// Every <see cref="ApplicationsOptions.IgnoredCheckInterval"/> marks as ignored («Проигнорировали») the applications
/// submitted more than <see cref="ApplicationsOptions.IgnoredAfter"/> ago that are neither answered nor rejected.
/// A missed run is made at once: the first run is on startup (covering the time the application was down), and the
/// schedule follows the wall clock, so a run due while the computer slept is made right after it wakes up.
/// A failed run (e.g. the database is unreachable) is retried after <see cref="RetryDelay"/>.
/// </summary>
public sealed partial class IgnoredApplicationsService(
    IApplicationStore store,
    IOptions<ApplicationsOptions> options,
    TimeProvider timeProvider,
    ILogger<IgnoredApplicationsService> logger) : BackgroundService
{
    /// <summary>How often the wall clock is compared with the next run: a timer may stand still while the computer sleeps.</summary>
    private static readonly TimeSpan ClockCheckInterval = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextRun = timeProvider.GetUtcNow();
        try
        {
            while (true)
            {
                var wait = nextRun - timeProvider.GetUtcNow();
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait < ClockCheckInterval ? wait : ClockCheckInterval, timeProvider, stoppingToken)
                        .ConfigureAwait(false);
                    continue;
                }

                var succeeded = await RunAsync(stoppingToken).ConfigureAwait(false);
                nextRun = timeProvider.GetUtcNow() + (succeeded ? options.Value.IgnoredCheckInterval : RetryDelay);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <returns>False if the run failed and should be retried.</returns>
    private async Task<bool> RunAsync(CancellationToken ct)
    {
        var ignoredAfter = options.Value.IgnoredAfter;
        try
        {
            var marked = await store.MarkIgnoredAsync(timeProvider.GetUtcNow() - ignoredAfter, ct).ConfigureAwait(false);
            if (marked > 0)
                LogMarked(marked, ignoredAfter);
            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            LogFailed(RetryDelay, ex);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Marked {Count} application(s) without a reply for over {IgnoredAfter} as ignored")]
    private partial void LogMarked(int count, TimeSpan ignoredAfter);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to mark ignored applications; retrying in {RetryDelay}")]
    private partial void LogFailed(TimeSpan retryDelay, Exception exception);
}
