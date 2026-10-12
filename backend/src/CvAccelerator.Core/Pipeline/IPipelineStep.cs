namespace CvAccelerator.Core.Pipeline;

/// <summary>A stateless pipeline step, registered in DI as a singleton.</summary>
public interface IPipelineStep
{
    /// <summary>Step name used in the "Pipeline:Steps" configuration, e.g. "adapt", "render-latex".</summary>
    string Name { get; }

    IReadOnlyCollection<ArtifactKey> Reads { get; }

    IReadOnlyCollection<ArtifactKey> Writes { get; }

    Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken);
}

/// <summary>
/// A step the pipeline may pause after (<see cref="PipelineContext.RequestPause"/>). The pipeline is resumed with
/// only this step's <see cref="IPipelineStep.Writes"/> restored, so later steps may read nothing produced before it.
/// </summary>
public interface IPipelineCheckpoint : IPipelineStep;
