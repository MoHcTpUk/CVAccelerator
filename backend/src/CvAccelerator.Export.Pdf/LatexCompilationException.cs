using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Export.Pdf;

/// <summary>LaTeX → PDF compilation failed. Details hold the log excerpt, stderr and the offending cv.tex lines.</summary>
public sealed class LatexCompilationException : PipelineException
{
    public LatexCompilationException(string message, string? details = null, Exception? innerException = null)
        : base(ExportPdfStep.StepName, message, details, innerException)
    {
    }
}
