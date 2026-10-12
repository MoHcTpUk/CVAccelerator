namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>Configuration section "Jobs".</summary>
public sealed class JobsOptions
{
    public const string SectionName = "Jobs";

    /// <summary>How long a finished job is kept after <c>FinishedAt</c>.</summary>
    public TimeSpan Ttl { get; set; } = TimeSpan.FromHours(2);

    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromMinutes(5);
}
