using CvAccelerator.Adaptation;
using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Llm.Orca;

/// <summary>
/// Orca CLI or the worker failed. Message is user-facing (Russian); Details hold the JSON answer, stderr and the tail
/// of the worker's transcript.
/// </summary>
public sealed class OrcaInvocationException : PipelineException
{
    public OrcaInvocationException(string message, string? details = null, Exception? innerException = null, string? errorCode = null)
        : base(CvAdaptationStep.StepName, message, details, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary><c>error.code</c> of the Orca answer (e.g. "selector_not_found"), if any.</summary>
    public string? ErrorCode { get; }
}
