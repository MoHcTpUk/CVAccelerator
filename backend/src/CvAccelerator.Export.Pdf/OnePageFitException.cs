using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Export.Pdf;

/// <summary>The CV does not fit on one page even with the densest layout.</summary>
public sealed class OnePageFitException : PipelineException
{
    public OnePageFitException(string message, string details, IReadOnlyList<FitAttempt> attempts)
        : base(ExportPdfStep.StepName, message, details)
    {
        Attempts = attempts;
    }

    /// <summary>All attempts in order, the last one has the densest layout tried.</summary>
    public IReadOnlyList<FitAttempt> Attempts { get; }
}
