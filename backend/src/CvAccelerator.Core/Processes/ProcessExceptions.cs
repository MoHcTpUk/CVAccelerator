namespace CvAccelerator.Core.Processes;

public sealed class ProcessTimeoutException : Exception
{
    public ProcessTimeoutException(
        ProcessSpec spec,
        TimeSpan timeout,
        string partialStandardOutput,
        string partialStandardError,
        Exception? innerException = null)
        : base($"Process '{spec.FileName}' did not finish within {timeout} and was killed.", innerException)
    {
        Spec = spec;
        Timeout = timeout;
        PartialStandardOutput = partialStandardOutput;
        PartialStandardError = partialStandardError;
    }

    public ProcessSpec Spec { get; }

    public TimeSpan Timeout { get; }

    public string PartialStandardOutput { get; }

    public string PartialStandardError { get; }
}

/// <summary>The executable was not found or could not be started.</summary>
public sealed class ProcessStartException : Exception
{
    public ProcessStartException(ProcessSpec spec, Exception? innerException = null)
        : base($"Failed to start process '{spec.FileName}': {innerException?.Message}", innerException)
    {
        Spec = spec;
    }

    public ProcessSpec Spec { get; }
}
