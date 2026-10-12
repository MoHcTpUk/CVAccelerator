namespace CvAccelerator.Core.Pipeline;

public sealed record PipelineError(string Step, string Message, string? Details);

public sealed record PipelineResult(bool Succeeded, PipelineError? Error)
{
    public static PipelineResult Success { get; } = new(true, null);

    /// <summary>Checkpoint step the pipeline paused after; neither succeeded nor failed.</summary>
    public string? PausedAtStep { get; init; }

    public static PipelineResult Failure(PipelineError error) => new(false, error);

    public static PipelineResult Paused(string step) => new(false, null) { PausedAtStep = step };
}
