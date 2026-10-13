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

    /// <summary>When set, steps up to and including this checkpoint are skipped (their artifacts are pre-set).</summary>
    public string? ResumeAfterStep { get; init; }

    /// <summary>Called after a step succeeds (not after a pause), before its success is reported.</summary>
    public Func<IPipelineStep, ArtifactBag, CancellationToken, Task>? StepSucceeded { get; init; }

    /// <summary>Set by <see cref="RequestPause"/>: the step progress message shown while the pipeline is paused.</summary>
    public string? PauseMessage { get; private set; }

    public bool PauseRequested => PauseMessage is not null;

    /// <summary>Asks the runner to stop after the current step. Allowed only in an <see cref="IPipelineCheckpoint"/>.</summary>
    public void RequestPause(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        PauseMessage = message;
    }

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

/// <param name="Summary">The step's report of what it did (e.g. the LLM agent's summary); kept until the step restarts.</param>
public sealed record StepProgress(
    string Step,
    StepState State,
    string? Message = null,
    TimeSpan? Elapsed = null,
    string? Summary = null);
