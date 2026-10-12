namespace CvAccelerator.Core.Pipeline;

public interface IPipelineRunner
{
    IReadOnlyList<string> StepNames { get; }

    /// <summary>Checks the configured step chain.</summary>
    /// <exception cref="PipelineConfigurationException">The chain is inconsistent.</exception>
    void Validate();

    Task<PipelineResult> RunAsync(PipelineContext context, CancellationToken cancellationToken);
}
