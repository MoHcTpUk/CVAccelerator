using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Adaptation;

/// <summary>Offline mode without an LLM: the base CV goes to the next steps unchanged.</summary>
public sealed class CopyBaseCvStep : IPipelineStep
{
    public const string StepName = "copy-base-cv";

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.AdaptedCv];

    public Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Artifacts.Set(ArtifactKeys.AdaptedCv, context.Request.BaseCv);
        return Task.CompletedTask;
    }
}
