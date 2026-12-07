using System.Globalization;
using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Export.Pdf;

/// <summary>
/// Compiles the rendered LaTeX to an A4 PDF. With the one-page limit (<see cref="Core.Jobs.AdaptationRequest.OnePage"/>)
/// the layout is densified until the PDF has one page; without it the document is compiled once with the standard
/// layout and may have several pages.
/// </summary>
public sealed partial class ExportPdfStep(
    OnePageFitter fitter,
    ILatexCompiler compiler,
    IPdfInspector inspector,
    ILogger<ExportPdfStep> logger) : IPipelineStep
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

        if (!context.Request.OnePage)
        {
            var pdf = await compiler.CompileAsync(latex, directory, cancellationToken).ConfigureAwait(false);
            var pages = inspector.GetPageCount(pdf);
            context.Progress.Report(new StepProgress(
                StepName,
                StepState.Running,
                string.Create(CultureInfo.InvariantCulture, $"Без подгонки под одну страницу: {pages} стр.")));

            LogExportedWithoutFit(pages, OnePageFitter.FormatLayout(latex.Layout), pdf.Length);
            context.Artifacts.Set(ArtifactKeys.Pdf, pdf);
            return;
        }

        var result = await fitter.FitAsync(cv, latex, directory, context.Progress, cancellationToken).ConfigureAwait(false);

        LogExported(result.Attempts, OnePageFitter.FormatFill(result.Fill), OnePageFitter.FormatLayout(result.Layout), result.Pdf.Length);
        context.Artifacts.Set(ArtifactKeys.Pdf, result.Pdf);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "PDF exported after {Attempts} attempt(s), page fill {Fill}, layout {Layout}, {PdfBytes} bytes")]
    private partial void LogExported(int attempts, string fill, string layout, int pdfBytes);

    [LoggerMessage(Level = LogLevel.Information, Message = "PDF exported without the one-page fit: {Pages} page(s), layout {Layout}, {PdfBytes} bytes")]
    private partial void LogExportedWithoutFit(int pages, string layout, int pdfBytes);
}
