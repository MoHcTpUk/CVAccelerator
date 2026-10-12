using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Rendering.Latex;

/// <summary>The LaTeX template is missing or fails to parse or run.</summary>
public sealed class LatexRenderException : PipelineException
{
    public LatexRenderException(string message, string? details = null, Exception? innerException = null)
        : base(RenderLatexStep.StepName, message, details, innerException)
    {
    }
}
