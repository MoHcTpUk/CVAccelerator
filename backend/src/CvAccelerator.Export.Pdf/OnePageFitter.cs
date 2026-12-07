using System.Globalization;
using System.Text;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf;

/// <param name="Fill">Page fill of the first page, see <see cref="IPdfInspector.GetFill"/>.</param>
public sealed record FitAttempt(int Number, LayoutOptions Layout, int Pages, double Fill, string? Strategy);

/// <param name="Pdf">One-page PDF.</param>
/// <param name="Layout">Layout of the chosen attempt.</param>
/// <param name="Attempts">Number of compilations, including the first one.</param>
/// <param name="Fill">Page fill of <paramref name="Pdf"/>.</param>
public sealed record FitResult(byte[] Pdf, LayoutOptions Layout, int Attempts, double Fill);

/// <summary>
/// Compiles the document and, while it has more than one page, re-renders it with denser layouts from the
/// <see cref="IFitStrategy"/> chain. Attempts are not retries: each one compiles a different layout.
/// <para>
/// Once the ladder has produced a one-page layout, the step that did it usually overshoots and leaves the bottom of
/// the page empty. The fitter then refines: binary search between the last two-page and the first one-page layout
/// (<see cref="LayoutInterpolation"/>) for the loosest layout that still fits, until the page fill reaches
/// <see cref="FitOptions.TargetFill"/>. The last few percent are closed by vertical justification
/// (<see cref="LayoutOptions.FlushBottom"/>). A document that fits with the initial layout is returned as is.
/// </para>
/// </summary>
public sealed partial class OnePageFitter
{
    public const string RefineStrategyName = "refine";
    public const string FlushBottomStrategyName = "flush-bottom";

    /// <summary>Refining stops when the search interval in t is not wider than this (at most 4 compilations).</summary>
    private const double MinRefineStep = 1.0 / 16;

    /// <summary>A page at least this full needs no vertical justification.</summary>
    private const double FullPage = 0.999;

    private readonly ILatexRenderer _renderer;
    private readonly ILatexCompiler _compiler;
    private readonly IPdfInspector _inspector;
    private readonly IReadOnlyList<IFitStrategy> _strategies;
    private readonly FitOptions _options;
    private readonly ILogger<OnePageFitter> _logger;

    public OnePageFitter(
        ILatexRenderer renderer,
        ILatexCompiler compiler,
        IPdfInspector inspector,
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
        if (!(_options.TargetFill > 0 && _options.TargetFill <= 1))
            throw new ArgumentOutOfRangeException(nameof(options), _options.TargetFill, "Latex:Fit:TargetFill must be in (0, 1].");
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

        // The initial layout fits: returned as is, no refining and no justification beyond the standard layout.
        var first = await CompileAsync(initial, null);
        if (first.Attempt.Pages == 1)
            return Result(first);

        // Phase 1: the densifying ladder, up to the first one-page layout.
        var over = initial.Layout;
        Candidate? fit = null;
        foreach (var strategy in _strategies)
        {
            while (fit is null && attempts.Count < _options.MaxAttempts && strategy.Next(over) is { } next)
            {
                var candidate = await CompileAsync(_renderer.Render(cv, next), strategy.Name);
                if (candidate.Attempt.Pages == 1)
                    fit = candidate;
                else
                    over = next;
            }

            if (fit is not null || attempts.Count >= _options.MaxAttempts)
                break;
        }

        if (fit is null)
            throw CreateFitException(attempts);

        // Phase 2: refine between the last two-page layout (t = 0) and the first one-page layout (t = 1). Any one-page
        // layout is acceptable and the fullest one wins: page count is not strictly monotonic in the layout.
        // One compilation is kept for the justification.
        var best = fit;
        var tried = new HashSet<LayoutOptions> { over, fit.Attempt.Layout };
        double low = 0, high = 1;
        while (best.Attempt.Fill < _options.TargetFill
            && high - low > MinRefineStep
            && attempts.Count < _options.MaxAttempts - 1)
        {
            var t = (low + high) / 2;
            var layout = LayoutInterpolation.Lerp(over, fit.Attempt.Layout, t);
            if (!tried.Add(layout))
                break;

            var candidate = await CompileAsync(_renderer.Render(cv, layout), RefineStrategyName);
            if (candidate.Attempt.Pages == 1)
            {
                high = t;
                if (candidate.Attempt.Fill > best.Attempt.Fill)
                    best = candidate;
            }
            else
            {
                low = t;
            }
        }

        // Phase 3: close the rest (less than a line) by stretching the spacing. A page that is far from full stays
        // ragged: stretching beyond the glue's "plus" would make the spacing look loose.
        if (best.Attempt.Fill >= _options.TargetFill
            && best.Attempt.Fill < FullPage
            && attempts.Count < _options.MaxAttempts)
        {
            var justified = await CompileAsync(
                _renderer.Render(cv, best.Attempt.Layout with { FlushBottom = true }),
                FlushBottomStrategyName);
            if (justified.Attempt.Pages == 1)
                best = justified;
        }

        progress.Report(new StepProgress(
            ExportPdfStep.StepName,
            StepState.Running,
            $"Подгонка под одну страницу: выбрана {Describe(best.Attempt)}"));
        return Result(best);

        FitResult Result(Candidate chosen) =>
            new(chosen.Pdf, chosen.Attempt.Layout, attempts.Count, chosen.Attempt.Fill);

        async Task<Candidate> CompileAsync(LatexDocument document, string? strategyName)
        {
            ct.ThrowIfCancellationRequested();

            var bytes = await _compiler.CompileAsync(document, directory, ct).ConfigureAwait(false);
            var pages = _inspector.GetPageCount(bytes);
            var fill = _inspector.GetFill(bytes, document.Layout.MarginIn);
            var attempt = new FitAttempt(attempts.Count + 1, document.Layout, pages, fill, strategyName);
            attempts.Add(attempt);

            LogAttempt(attempt.Number, strategyName ?? "initial", pages, fill, FormatLayout(document.Layout));
            progress.Report(new StepProgress(ExportPdfStep.StepName, StepState.Running, $"Подгонка под одну страницу: {Describe(attempt)}"));
            return new Candidate(bytes, attempt);
        }
    }

    /// <summary>"попытка 3 — 2 стр.; шрифт 10.5pt, поля 0.35in; заполнено 87%".</summary>
    internal static string Describe(FitAttempt attempt) => string.Create(
        CultureInfo.InvariantCulture,
        $"попытка {attempt.Number} — {attempt.Pages} стр.; шрифт {attempt.Layout.FontSizePt:0.##}pt, поля {attempt.Layout.MarginIn:0.##}in; " +
        $"заполнено {FormatFill(attempt.Fill)}");

    /// <summary>"87%"; rounded down, so that 94.6% is not shown as the 95% target.</summary>
    internal static string FormatFill(double fill) => string.Create(
        CultureInfo.InvariantCulture,
        $"{Math.Floor(Math.Clamp(fill, 0, 1) * 100):0}%");

    internal static string FormatLayout(LayoutOptions l) => string.Create(
        CultureInfo.InvariantCulture,
        $"FontSizePt={l.FontSizePt}, LineSpacing={l.LineSpacing}, MarginIn={l.MarginIn}, NameSkipPt={l.NameSkipPt}, " +
        $"AddressSkipPt={l.AddressSkipPt}, SectionSkipPt={l.SectionSkipPt}, SectionLineSkipPt={l.SectionLineSkipPt}, " +
        $"ParSkipRatio={l.ParSkipRatio}, BulletSepPt={l.BulletSepPt}, JobSkipPt={l.JobSkipPt}, FlushBottom={l.FlushBottom}");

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

    private sealed record Candidate(byte[] Pdf, FitAttempt Attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Fit attempt {Attempt} ({Strategy}): {Pages} page(s), fill {Fill}; layout {Layout}")]
    private partial void LogAttempt(int attempt, string strategy, int pages, double fill, string layout);
}
