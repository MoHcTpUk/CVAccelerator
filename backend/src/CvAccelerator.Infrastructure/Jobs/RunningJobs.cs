using System.Collections.Concurrent;
using CvAccelerator.Core.Jobs;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>Cancellation sources of the jobs being processed.</summary>
public sealed class RunningJobs : IJobCanceller
{
    private readonly ConcurrentDictionary<JobId, CancellationTokenSource> _running = new();

    /// <summary>
    /// Registers the job; the returned source is cancelled by <see cref="Cancel"/> or with <paramref name="ct"/>.
    /// Dispose it when the job is done.
    /// </summary>
    public Registration Start(JobId id, CancellationToken ct)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _running[id] = cts;
        return new Registration(this, id, cts);
    }

    public void Cancel(JobId id)
    {
        if (!_running.TryGetValue(id, out var cts))
            return;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The job has just finished.
        }
    }

    public sealed class Registration(RunningJobs owner, JobId id, CancellationTokenSource cts) : IDisposable
    {
        public CancellationToken Token => cts.Token;

        public void Dispose()
        {
            owner._running.TryRemove(new KeyValuePair<JobId, CancellationTokenSource>(id, cts));
            cts.Dispose();
        }
    }
}
