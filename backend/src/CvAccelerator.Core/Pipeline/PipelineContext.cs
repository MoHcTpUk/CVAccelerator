using CvAccelerator.Core.Jobs;

namespace CvAccelerator.Core.Pipeline;

public sealed class PipelineContext
{
    public required JobId JobId { get; init; }

    /// <summary>Vacancy, base CV, agent and model. Available to all steps; not an artifact.</summary>
    public required AdaptationRequest Request { get; init; }

    /// <summary>Temporary working directory of the job.</summary>
    public required DirectoryInfo WorkDir { get; init; }

    public ArtifactBag Artifacts { get; } = new();

    public IProgress<StepProgress> Progress { get; init; } = NullProgress.Instance;

    private sealed class NullProgress : IProgress<StepProgress>
    {
        public static readonly NullProgress Instance = new();

        public void Report(StepProgress value)
        {
        }
    }
}

public enum StepState
{
    Started,

    /// <summary>Intermediate message from a running step.</summary>
    Running,
    Succeeded,
    Failed,
}

public sealed record StepProgress(string Step, StepState State, string? Message = null, TimeSpan? Elapsed = null);
