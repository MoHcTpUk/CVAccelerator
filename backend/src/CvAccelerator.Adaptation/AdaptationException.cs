using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Adaptation;

/// <summary>The model's answer is not a usable CV. Details hold the beginning of the answer.</summary>
public sealed class AdaptationException : PipelineException
{
    public AdaptationException(string message, string? details = null, Exception? innerException = null)
        : base(CvAdaptationStep.StepName, message, details, innerException)
    {
    }
}
