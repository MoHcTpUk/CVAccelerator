using CvAccelerator.Adaptation;
using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Llm.OpenRouter;

/// <summary>
/// OpenRouter or the model failed. Message is user-facing (Russian); Details hold the beginning of the API answer.
/// </summary>
public sealed class OpenRouterException : PipelineException
{
    public OpenRouterException(string message, string? details = null, Exception? innerException = null)
        : base(CvAdaptationStep.StepName, message, details, innerException)
    {
    }
}
