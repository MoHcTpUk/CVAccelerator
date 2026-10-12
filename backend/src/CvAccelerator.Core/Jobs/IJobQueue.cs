namespace CvAccelerator.Core.Jobs;

/// <summary>Queue of jobs waiting for the background processor.</summary>
public interface IJobQueue
{
    /// <summary>Adds the job to the queue. <c>false</c> when the queue is full.</summary>
    bool TryEnqueue(JobId id);

    /// <summary>Yields queued jobs until <paramref name="ct"/> is cancelled.</summary>
    IAsyncEnumerable<JobId> DequeueAllAsync(CancellationToken ct);
}
