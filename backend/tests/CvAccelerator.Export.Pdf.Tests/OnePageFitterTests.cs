using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class OnePageFitterTests
{
    private static readonly CvDocument Cv = new() { Basics = new CvBasics { Name = "Ann" } };
    private static readonly LatexDocument Initial = new("initial", "/assets", LayoutOptions.Default);
    private static readonly DirectoryInfo Directory = new(Path.GetTempPath());

    [Fact]
    public async Task OnePage_Immediately_CompilesOnce()
    {
        var renderer = new FakeRenderer();
        var compiler = new FakeCompiler(1);
        var progress = new RecordingProgress<StepProgress>();

        var result = await CreateFitter(renderer, compiler).FitAsync(Cv, Initial, Directory, progress, TestContext.Current.CancellationToken);

        result.Attempts.ShouldBe(1);
        result.Layout.ShouldBe(LayoutOptions.Default);
        compiler.Documents.ShouldBe([Initial]);
        renderer.Layouts.ShouldBeEmpty();
        progress.Values.Count.ShouldBe(1);
    }

    [Fact]
    public async Task TwoPages_ThenOneOnThirdAttempt_CompilesExactlyThreeTimes()
    {
        var renderer = new FakeRenderer();
        var compiler = new FakeCompiler(2, 2, 1);
        var progress = new RecordingProgress<StepProgress>();

        var result = await CreateFitter(renderer, compiler).FitAsync(Cv, Initial, Directory, progress, TestContext.Current.CancellationToken);

        var compact = new CompactSpacingStrategy();
        var first = compact.Next(LayoutOptions.Default)!;
        var second = compact.Next(first)!;
        result.Attempts.ShouldBe(3);
        result.Layout.ShouldBe(second);
        renderer.Layouts.ShouldBe([first, second]);
        compiler.Documents.Count.ShouldBe(3);
        compiler.Documents.Skip(1).Select(d => d.Layout).ShouldBe([first, second]);
        progress.Values.Select(p => p.Message).ShouldBe(
        [
            "Подгонка под одну страницу: попытка 1 — 2 стр.; шрифт 11pt, поля 0.4in",
            "Подгонка под одну страницу: попытка 2 — 2 стр.; шрифт 11pt, поля 0.4in",
            "Подгонка под одну страницу: попытка 3 — 1 стр.; шрифт 11pt, поля 0.4in",
        ]);
        progress.Values.ShouldAllBe(p => p.Step == "export-pdf" && p.State == StepState.Running);
    }

    [Fact]
    public async Task StrategiesAreAppliedInOrder_EachStartingFromThePreviousResult()
    {
        var renderer = new FakeRenderer();
        var compiler = new FakeCompiler(2);

        await Should.ThrowAsync<OnePageFitException>(() =>
            CreateFitter(renderer, compiler, maxAttempts: 100).FitAsync(Cv, Initial, Directory, new RecordingProgress<StepProgress>(), TestContext.Current.CancellationToken));

        var expected = new List<LayoutOptions>();
        var current = LayoutOptions.Default;
        foreach (var strategy in new IFitStrategy[] { new CompactSpacingStrategy(), new ShrinkMarginsStrategy(), new ShrinkFontStrategy() })
        {
            while (strategy.Next(current) is { } next)
                expected.Add(current = next);
        }

        renderer.Layouts.ShouldBe(expected);
        renderer.Layouts.Select(l => l.MarginIn).ShouldBe([0.4m, 0.4m, 0.35m, 0.3m, 0.3m, 0.3m]);
        renderer.Layouts.Select(l => l.FontSizePt).ShouldBe([11m, 11m, 11m, 11m, 10.5m, 10m]);
    }

    [Fact]
    public async Task StrategiesAreSortedByOrder_RegardlessOfRegistrationOrder()
    {
        var renderer = new FakeRenderer();
        var fitter = new OnePageFitter(
            renderer,
            new FakeCompiler(2, 1),
            new PdfInspector(),
            [new ShrinkFontStrategy(), new ShrinkMarginsStrategy(), new CompactSpacingStrategy()],
            Options.Create(new FitOptions()),
            NullLogger<OnePageFitter>.Instance);

        await fitter.FitAsync(Cv, Initial, Directory, new RecordingProgress<StepProgress>(), TestContext.Current.CancellationToken);

        renderer.Layouts.ShouldBe([new CompactSpacingStrategy().Next(LayoutOptions.Default)!]);
    }

    [Fact]
    public async Task AlwaysTwoPages_ThrowsOnePageFitExceptionWithHistory()
    {
        var compiler = new FakeCompiler(2);

        var ex = await Should.ThrowAsync<OnePageFitException>(() =>
            CreateFitter(new FakeRenderer(), compiler).FitAsync(Cv, Initial, Directory, new RecordingProgress<StepProgress>(), TestContext.Current.CancellationToken));

        ex.Step.ShouldBe("export-pdf");
        ex.Message.ShouldBe("CV не помещается на одну страницу даже при минимальных параметрах вёрстки (страниц: 2). Сократите содержимое.");
        compiler.Documents.Count.ShouldBe(7);
        ex.Attempts.Count.ShouldBe(7);
        ex.Attempts.Select(a => a.Pages).ShouldAllBe(p => p == 2);
        ex.Attempts.Select(a => a.Strategy).ShouldBe(
            [null, "compact-spacing", "compact-spacing", "shrink-margins", "shrink-margins", "shrink-font", "shrink-font"]);
        ex.Details.ShouldNotBeNull();
        ex.Details.ShouldContain("Last layout: FontSizePt=10, LineSpacing=1.2, MarginIn=0.3");
        ex.Details.ShouldContain("1. initial: 2 pages");
        ex.Details.ShouldContain("7. shrink-font: 2 pages");
    }

    [Fact]
    public async Task CompilationErrorOnSecondAttempt_IsRethrownWithoutFurtherAttempts()
    {
        var error = new LatexCompilationException("boom");
        var compiler = new FakeCompiler(2, error, 1);

        var ex = await Should.ThrowAsync<LatexCompilationException>(() =>
            CreateFitter(new FakeRenderer(), compiler).FitAsync(Cv, Initial, Directory, new RecordingProgress<StepProgress>(), TestContext.Current.CancellationToken));

        ex.ShouldBeSameAs(error);
        compiler.Documents.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public async Task MaxAttempts_IsRespected(int maxAttempts)
    {
        var compiler = new FakeCompiler(2);

        var ex = await Should.ThrowAsync<OnePageFitException>(() =>
            CreateFitter(new FakeRenderer(), compiler, maxAttempts).FitAsync(Cv, Initial, Directory, new RecordingProgress<StepProgress>(), TestContext.Current.CancellationToken));

        compiler.Documents.Count.ShouldBe(maxAttempts);
        ex.Attempts.Count.ShouldBe(maxAttempts);
    }

    [Fact]
    public async Task SuccessOnLastAllowedAttempt_Succeeds()
    {
        var compiler = new FakeCompiler(2, 2, 2, 1);

        var result = await CreateFitter(new FakeRenderer(), compiler, maxAttempts: 4)
            .FitAsync(Cv, Initial, Directory, new RecordingProgress<StepProgress>(), TestContext.Current.CancellationToken);

        result.Attempts.ShouldBe(4);
        result.Layout.MarginIn.ShouldBe(0.35m);
    }

    [Fact]
    public void MaxAttemptsBelowOne_IsRejected()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => CreateFitter(new FakeRenderer(), new FakeCompiler(1), maxAttempts: 0));
    }

    internal static OnePageFitter CreateFitter(ILatexRenderer renderer, ILatexCompiler compiler, int maxAttempts = 10) => new(
        renderer,
        compiler,
        new PdfInspector(),
        [new CompactSpacingStrategy(), new ShrinkMarginsStrategy(), new ShrinkFontStrategy()],
        Options.Create(new FitOptions { MaxAttempts = maxAttempts }),
        NullLogger<OnePageFitter>.Instance);
}
