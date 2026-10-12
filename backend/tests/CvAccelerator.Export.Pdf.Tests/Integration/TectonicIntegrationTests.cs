using System.Diagnostics;
using System.Text.RegularExpressions;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace CvAccelerator.Export.Pdf.Tests.Integration;

/// <summary>Real Tectonic. PDFs are saved to TestResults/export-pdf in the repository root for manual review.</summary>
public sealed partial class TectonicIntegrationTests : IDisposable
{
    private readonly PdfExportServices _services;

    public TectonicIntegrationTests()
    {
        Tectonic.SkipIfMissing();
        _services = new PdfExportServices();
    }

    public void Dispose() => _services?.Dispose();

    [Fact]
    public async Task BaseCv_OnePageA4_WithExtractableTextAndMetadata()
    {
        var cv = TestCv.LoadBaseCv();
        var progress = new RecordingProgress<StepProgress>();

        var stopwatch = Stopwatch.StartNew();
        var pdf = await _services.RunPipelineAsync(cv, progress);
        Log($"base-cv: {stopwatch.ElapsedMilliseconds} ms, {pdf.Length} bytes");
        Save("base-cv.pdf", pdf);

        var inspector = new PdfInspector();
        inspector.GetPageCount(pdf).ShouldBe(1);
        inspector.IsA4(pdf).ShouldBeTrue();
        progress.Values.Count.ShouldBe(1, "The base CV must fit without densifying the layout");

        var text = ExtractText(pdf);
        text.ShouldContain(cv.Basics!.Name!, Case.Insensitive);
        foreach (var heading in new[] { "SUMMARY", "SKILLS", "EXPERIENCE", "EDUCATION" })
            text.ShouldContain(heading);
        foreach (var keyword in cv.Skills!.SelectMany(s => s.Keywords ?? []))
            text.ShouldContain(keyword);
        foreach (var position in cv.Work!.Select(w => w.Position!))
            text.ShouldContain(position);

        using var document = PdfDocument.Open(pdf);
        document.Information.Title.ShouldNotBeNullOrWhiteSpace();
        document.Information.Title.ShouldContain(cv.Basics.Name!);
        document.Information.Author.ShouldBe(cv.Basics.Name);
        document.Information.Keywords.ShouldNotBeNullOrWhiteSpace();
        document.Information.Keywords.ShouldContain("Kubernetes");
    }

    /// <summary>
    /// Highlights ×2, not ×3 as in the plan: ×3 stays at 2 pages even with the densest layout above the readability
    /// floors, ×2 fits on the last attempt (font 10pt).
    /// </summary>
    [Fact]
    public async Task LongCv_FitsOnOnePageAfterDensifying()
    {
        var result = await _services.FitAsync(TestCv.WithRepeatedHighlights(2));
        Save("long-cv.pdf", result.Pdf);
        Log($"long-cv: {result.Attempts} attempts, final layout {OnePageFitter.FormatLayout(result.Layout)}");

        result.Attempts.ShouldBeGreaterThan(1);
        new PdfInspector().GetPageCount(result.Pdf).ShouldBe(1);
        new PdfInspector().IsA4(result.Pdf).ShouldBeTrue();
        result.Layout.ShouldNotBe(LayoutOptions.Default);
    }

    [Fact]
    public async Task HugeCv_ThrowsOnePageFitException()
    {
        var ex = await Should.ThrowAsync<OnePageFitException>(() => _services.FitAsync(TestCv.WithRepeatedHighlights(10)));
        Log($"huge-cv: {ex.Message}{Environment.NewLine}{ex.Details}");

        ex.Step.ShouldBe("export-pdf");
        ex.Attempts.Count.ShouldBe(7);
        ex.Attempts[^1].Pages.ShouldBeGreaterThan(1);
        ex.Message.ShouldStartWith("CV не помещается на одну страницу");
    }

    [Fact]
    public async Task PoisonedCv_CompilesWithoutErrors()
    {
        var cv = TestCv.Poisoned();
        var document = _services.Get<ILatexRenderer>().Render(cv, LayoutOptions.Default);

        var pdf = await _services.Get<ILatexCompiler>().CompileAsync(document, _services.WorkDir, TestContext.Current.CancellationToken);
        Save("poisoned-cv.pdf", pdf);

        var text = ExtractText(pdf);
        text.ShouldContain(@"x\y{z}&50%$#_~^ a--b next line");
        text.ShouldContain("Shmatkov Oleg" + @"x\y{z}&50%$#_~^", Case.Insensitive);
    }

    /// <summary>Regression (part 8, E3): Latin Modern has no Cyrillic, so Russian text came out as missing glyphs.</summary>
    [Fact]
    public async Task CyrillicText_IsRenderedAndExtractable()
    {
        const string summary = "Ведущий backend-разработчик (.NET): Жирный ёж, Chișinău.";
        var cv = TestCv.LoadBaseCv();
        cv = cv with { Basics = cv.Basics! with { Summary = summary } };

        var pdf = await _services.RunPipelineAsync(cv);
        Save("cyrillic-cv.pdf", pdf);

        ExtractText(pdf).ShouldContain(summary);
    }

    [Fact]
    public async Task ProfileUrl_IsPreservedInPdfLink()
    {
        const string url = "https://example.com/a_b/c~d?x=1&y=2#frag";
        var cv = TestCv.LoadBaseCv();
        cv = cv with
        {
            Basics = cv.Basics! with
            {
                Profiles = [new CvProfile { Network = "Site", Username = "example", Url = url }],
            },
        };

        var pdf = await _services.RunPipelineAsync(cv);
        Save("url-cv.pdf", pdf);

        using var document = PdfDocument.Open(pdf);
        var uris = document.GetPage(1).GetHyperlinks().Select(h => h.Uri).ToList();
        uris.ShouldContain(url, $"Links: {string.Join(", ", uris)}");
    }

    [Fact]
    public async Task BrokenLatex_ThrowsLatexCompilationExceptionWithLine()
    {
        var rendered = _services.Get<ILatexRenderer>().Render(TestCv.LoadBaseCv(), LayoutOptions.Default);
        var source = rendered.Source.Replace("\\begin{document}\n", "\\begin{document}\n\\undefinedmacro\n", StringComparison.Ordinal);
        source.ShouldNotBe(rendered.Source);
        var line = source.Split('\n').ToList().IndexOf("\\undefinedmacro") + 1;

        var ex = await Should.ThrowAsync<LatexCompilationException>(() =>
            _services.Get<ILatexCompiler>().CompileAsync(rendered with { Source = source }, _services.WorkDir, TestContext.Current.CancellationToken));
        Log($"{ex.Message}{Environment.NewLine}{ex.Details}");

        ex.Message.ShouldContain("Undefined control sequence");
        ex.Message.ShouldContain($"(строка {line})");
        ex.Details.ShouldNotBeNull();
        ex.Details.ShouldContain(@"\undefinedmacro");
    }

    private static string ExtractText(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        var text = string.Join(' ', document.GetPages().Select(p => ContentOrderTextExtractor.GetText(p)));
        return Whitespace().Replace(text, " ");
    }

    private static void Save(string name, byte[] pdf) =>
        File.WriteAllBytes(Path.Combine(TestPaths.ResultsDirectory.FullName, name), pdf);

    private static void Log(string message) => IntegrationLog.Write(message);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
