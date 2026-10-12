namespace CvAccelerator.Core.Pipeline;

public sealed record PipelineError(string Step, string Message, string? Details);

public sealed record PipelineResult(bool Succeeded, PipelineError? Error)
{
    public static PipelineResult Success { get; } = new(true, null);

    public static PipelineResult Failure(PipelineError error) => new(false, error);
}
