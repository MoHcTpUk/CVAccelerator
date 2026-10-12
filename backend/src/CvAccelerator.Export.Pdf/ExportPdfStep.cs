using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Export.Pdf;

/// <summary>Compiles the rendered LaTeX to a one-page A4 PDF, densifying the layout when needed.</summary>
public sealed partial class ExportPdfStep(OnePageFitter fitter, ILogger<ExportPdfStep> logger) : IPipelineStep
{
    public const string StepName = "export-pdf";

    /// <summary>Compilation directory inside the job working directory.</summary>
    public const string LatexDirectoryName = "latex";

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [ArtifactKeys.AdaptedCv, ArtifactKeys.Latex];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.Pdf];

    public async Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var cv = context.Artifacts.Get(ArtifactKeys.AdaptedCv);
        var latex = context.Artifacts.Get(ArtifactKeys.Latex);
        var directory = new DirectoryInfo(Path.Combine(context.WorkDir.FullName, LatexDirectoryName));

        var result = await fitter.FitAsync(cv, latex, directory, context.Progress, cancellationToken).ConfigureAwait(false);

        LogExported(result.Attempts, OnePageFitter.FormatLayout(result.Layout), result.Pdf.Length);
        context.Artifacts.Set(ArtifactKeys.Pdf, result.Pdf);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "PDF exported after {Attempts} attempt(s), layout {Layout}, {PdfBytes} bytes")]
    private partial void LogExported(int attempts, string layout, int pdfBytes);
}
