namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>Configuration section "Jobs".</summary>
public sealed class JobsOptions
{
    public const string SectionName = "Jobs";

    /// <summary>How long a finished job is kept after <c>FinishedAt</c>.</summary>
    public TimeSpan Ttl { get; set; } = TimeSpan.FromHours(2);

    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How many jobs run at the same time.</summary>
    public int MaxConcurrency { get; set; } = 3;

    /// <summary>How many jobs may wait in the queue; beyond that new jobs are rejected.</summary>
    public int QueueCapacity { get; set; } = 100;
}
