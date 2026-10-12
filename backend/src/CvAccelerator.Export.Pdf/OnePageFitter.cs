using System.Globalization;
using System.Text;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf;

public sealed record FitAttempt(int Number, LayoutOptions Layout, int Pages, string? Strategy);

/// <param name="Pdf">One-page PDF.</param>
/// <param name="Layout">Layout of the successful attempt.</param>
/// <param name="Attempts">Number of compilations, including the first one.</param>
public sealed record FitResult(byte[] Pdf, LayoutOptions Layout, int Attempts);

/// <summary>
/// Compiles the document and, while it has more than one page, re-renders it with denser layouts from the
/// <see cref="IFitStrategy"/> chain. Attempts are not retries: each one compiles a different layout.
/// </summary>
public sealed partial class OnePageFitter
{
    private readonly ILatexRenderer _renderer;
    private readonly ILatexCompiler _compiler;
    private readonly PdfInspector _inspector;
    private readonly IReadOnlyList<IFitStrategy> _strategies;
    private readonly FitOptions _options;
    private readonly ILogger<OnePageFitter> _logger;

    public OnePageFitter(
        ILatexRenderer renderer,
        ILatexCompiler compiler,
        PdfInspector inspector,
        IEnumerable<IFitStrategy> strategies,
        IOptions<FitOptions> options,
        ILogger<OnePageFitter> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _renderer = renderer;
        _compiler = compiler;
        _inspector = inspector;
        _strategies = strategies.OrderBy(s => s.Order).ToList();
        _options = options.Value;
        _logger = logger;

        if (_options.MaxAttempts < 1)
            throw new ArgumentOutOfRangeException(nameof(options), _options.MaxAttempts, "Latex:Fit:MaxAttempts must be at least 1.");
    }

    public async Task<FitResult> FitAsync(
        CvDocument cv,
        LatexDocument initial,
        DirectoryInfo directory,
        IProgress<StepProgress> progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cv);
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(progress);

        var attempts = new List<FitAttempt>();

        var pdf = await CompileAsync(initial, null);
        if (attempts[^1].Pages == 1)
            return new FitResult(pdf, initial.Layout, attempts.Count);

        var current = initial.Layout;
        foreach (var strategy in _strategies)
        {
            while (attempts.Count < _options.MaxAttempts && strategy.Next(current) is { } next)
            {
                current = next;
                pdf = await CompileAsync(_renderer.Render(cv, current), strategy.Name);
                if (attempts[^1].Pages == 1)
                    return new FitResult(pdf, current, attempts.Count);
            }

            if (attempts.Count >= _options.MaxAttempts)
                break;
        }

        throw CreateFitException(attempts);

        async Task<byte[]> CompileAsync(LatexDocument document, string? strategyName)
        {
            ct.ThrowIfCancellationRequested();

            var bytes = await _compiler.CompileAsync(document, directory, ct).ConfigureAwait(false);
            var pages = _inspector.GetPageCount(bytes);
            var attempt = new FitAttempt(attempts.Count + 1, document.Layout, pages, strategyName);
            attempts.Add(attempt);

            LogAttempt(attempt.Number, strategyName ?? "initial", pages, FormatLayout(document.Layout));
            progress.Report(new StepProgress(ExportPdfStep.StepName, StepState.Running, $"Подгонка под одну страницу: {Describe(attempt)}"));
            return bytes;
        }
    }

    /// <summary>"попытка 3 — 2 стр.; шрифт 10.5pt, поля 0.35in".</summary>
    internal static string Describe(FitAttempt attempt) => string.Create(
        CultureInfo.InvariantCulture,
        $"попытка {attempt.Number} — {attempt.Pages} стр.; шрифт {attempt.Layout.FontSizePt}pt, поля {attempt.Layout.MarginIn}in");

    internal static string FormatLayout(LayoutOptions l) => string.Create(
        CultureInfo.InvariantCulture,
        $"FontSizePt={l.FontSizePt}, LineSpacing={l.LineSpacing}, MarginIn={l.MarginIn}, NameSkipPt={l.NameSkipPt}, " +
        $"AddressSkipPt={l.AddressSkipPt}, SectionSkipPt={l.SectionSkipPt}, SectionLineSkipPt={l.SectionLineSkipPt}, " +
        $"ParSkipRatio={l.ParSkipRatio}, BulletSepPt={l.BulletSepPt}, JobSkipPt={l.JobSkipPt}");

    private static OnePageFitException CreateFitException(List<FitAttempt> attempts)
    {
        var last = attempts[^1];
        var details = new StringBuilder();
        details.AppendLine(CultureInfo.InvariantCulture, $"Last layout: {FormatLayout(last.Layout)}");
        details.AppendLine("Attempts:");
        foreach (var a in attempts)
            details.AppendLine(CultureInfo.InvariantCulture, $"  {a.Number}. {a.Strategy ?? "initial"}: {a.Pages} pages");

        return new OnePageFitException(
            string.Create(
                CultureInfo.InvariantCulture,
                $"CV не помещается на одну страницу даже при минимальных параметрах вёрстки (страниц: {last.Pages}). Сократите содержимое."),
            details.ToString().TrimEnd(),
            attempts);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Fit attempt {Attempt} ({Strategy}): {Pages} page(s); layout {Layout}")]
    private partial void LogAttempt(int attempt, string strategy, int pages, string layout);
}
