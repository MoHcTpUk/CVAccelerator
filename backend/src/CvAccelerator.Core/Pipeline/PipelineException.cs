namespace CvAccelerator.Core.Pipeline;

/// <summary>Base class for step errors. Message is user-facing (Russian); Details hold diagnostics.</summary>
public abstract class PipelineException : Exception
{
    protected PipelineException(string step, string message, string? details = null, Exception? innerException = null)
        : base(message, innerException)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(step);
        Step = step;
        Details = details;
    }

    public string Step { get; }

    /// <summary>Orca/Tectonic stderr, log excerpt, etc.</summary>
    public string? Details { get; }
}

/// <summary>The configured pipeline is inconsistent (unknown step, broken artifact chain, ...).</summary>
public sealed class PipelineConfigurationException : Exception
{
    public PipelineConfigurationException(string message)
        : base(message)
    {
    }
}
