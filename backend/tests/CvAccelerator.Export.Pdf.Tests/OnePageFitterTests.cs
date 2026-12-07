using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CvAccelerator.Export.Pdf.Tests;

/// <summary>
/// With <see cref="LineModel"/> of 62 lines the ladder overshoots: 2 pages at 10.5pt (807pt of 799pt), 1 page at
/// 10pt with line spacing 1.2 (fill 93%), after 7 compilations. The middle layout (10.25pt, 1.22) fills 97%.
/// </summary>
public sealed class OnePageFitterTests
{
    private const int OvershootLines = 62;

    [Fact]
    public async Task Initial_layout_that_fits_is_returned_after_one_compilation()
    {
        var (fitter, compiler) = Fitters.Create(LineModel.Of(40));
        var progress = new ListProgress();

        var result = await fitter.FitAsync(progress);

        Assert.Equal(1, result.Attempts);
        Assert.Equal(LayoutOptions.Default, result.Layout);
        Assert.False(result.Layout.FlushBottom);
        Assert.Equal(0.696, result.Fill, 3);
        Assert.Single(compiler.Compiled);
        var message = Assert.Single(progress.Messages);
        Assert.Contains("заполнено 69%", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Overshoot_is_refined_to_the_target_fill_and_justified()
    {
        var (fitter, compiler) = Fitters.Create(LineModel.Of(OvershootLines));
        var progress = new ListProgress();

        var result = await fitter.FitAsync(progress);

        // 7 ladder compilations, 1 refining (10.25pt fills 97%), 1 justification.
        Assert.Equal(9, result.Attempts);
        Assert.Equal(10.25m, result.Layout.FontSizePt);
        Assert.Equal(1.22m, result.Layout.LineSpacing);
        Assert.True(result.Layout.FlushBottom);
        Assert.Equal(1.0, result.Fill);
        Assert.Equal(10m, compiler.Compiled[6].FontSizePt);
        Assert.Contains("выбрана попытка 9", progress.Messages[^1], StringComparison.Ordinal);
        Assert.Contains("заполнено 100%", progress.Messages[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refining_keeps_the_fullest_one_page_layout()
    {
        // Not monotonic: the middle layout fits but is emptier than the ladder's one-page layout.
        var lines = LineModel.Of(OvershootLines);
        var (fitter, _) = Fitters.Create(l => l.FontSizePt == 10.25m && !l.FlushBottom ? new PageModel(1, 0.90) : lines(l));

        var result = await fitter.FitAsync(new ListProgress());

        // t = 0.5 → 90% (kept 93%), t = 0.25 → 10.4pt, 99%; then justification.
        Assert.Equal(10.4m, result.Layout.FontSizePt);
        Assert.Equal(1.23m, result.Layout.LineSpacing);
        Assert.True(result.Layout.FlushBottom);
        Assert.Equal(10, result.Attempts);
    }

    [Fact]
    public async Task Refining_stops_after_four_compilations_and_a_ragged_page_is_not_justified()
    {
        // Every one-page layout fills 90%: the target is never reached.
        var lines = LineModel.Of(OvershootLines);
        var (fitter, compiler) = Fitters.Create(l => lines(l) is { Pages: 1 } m ? m with { Fill = 0.90 } : lines(l));

        var result = await fitter.FitAsync(new ListProgress());

        Assert.InRange(result.Attempts - 7, 1, 4);
        Assert.Equal(compiler.Compiled.Count, result.Attempts);
        Assert.DoesNotContain(compiler.Compiled, l => l.FlushBottom);
        Assert.Equal(0.90, result.Fill);
    }

    [Fact]
    public async Task One_compilation_is_kept_for_the_justification()
    {
        var (fitter, compiler) = Fitters.Create(LineModel.Of(OvershootLines), maxAttempts: 9);

        var result = await fitter.FitAsync(new ListProgress());

        Assert.Equal(9, result.Attempts);
        Assert.True(compiler.Compiled[^1].FlushBottom);
        Assert.Equal(10.25m, compiler.Compiled[^2].FontSizePt);
    }

    [Fact]
    public async Task Best_one_page_layout_is_returned_when_the_budget_ends_before_the_target()
    {
        var (fitter, _) = Fitters.Create(LineModel.Of(OvershootLines), maxAttempts: 8);
        var progress = new ListProgress();

        var result = await fitter.FitAsync(progress);

        Assert.Equal(7, result.Attempts);
        Assert.Equal(10m, result.Layout.FontSizePt);
        Assert.False(result.Layout.FlushBottom);
        Assert.Equal(0.931, result.Fill, 3);
        Assert.Contains("заполнено 93%", progress.Messages[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Justification_that_breaks_the_page_is_dropped()
    {
        var lines = LineModel.Of(OvershootLines);
        var (fitter, _) = Fitters.Create(l => l.FlushBottom ? new PageModel(2, 1) : lines(l));
        var progress = new ListProgress();

        var result = await fitter.FitAsync(progress);

        Assert.Equal(9, result.Attempts);
        Assert.False(result.Layout.FlushBottom);
        Assert.Equal(10.25m, result.Layout.FontSizePt);
        Assert.Equal(0.971, result.Fill, 3);
        Assert.Contains("выбрана попытка 8", progress.Messages[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Too_long_cv_still_fails()
    {
        var (fitter, compiler) = Fitters.Create(LineModel.Of(80));

        var ex = await Assert.ThrowsAsync<OnePageFitException>(() => fitter.FitAsync(new ListProgress()));

        Assert.Equal(7, ex.Attempts.Count);
        Assert.Equal(7, compiler.Compiled.Count);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.1)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    public void Target_fill_outside_the_range_is_rejected(double targetFill)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OnePageFitter(
            new FakeRenderer(),
            new FakeCompiler(LineModel.Of(1)),
            new FakeInspector(new FakeCompiler(LineModel.Of(1))),
            [],
            Options.Create(new FitOptions { TargetFill = targetFill }),
            NullLogger<OnePageFitter>.Instance));
    }

    [Fact]
    public void Attempt_description_includes_the_fill()
    {
        var attempt = new FitAttempt(3, LayoutOptions.Default with { FontSizePt = 10.5m, MarginIn = 0.35m }, 2, 0.876, "shrink-font");

        Assert.Equal("попытка 3 — 2 стр.; шрифт 10.5pt, поля 0.35in; заполнено 87%", OnePageFitter.Describe(attempt));
    }

    [Theory]
    [InlineData(0.946, "94%")]
    [InlineData(0.95, "95%")]
    [InlineData(1.0, "100%")]
    [InlineData(1.2, "100%")]
    public void Fill_is_rounded_down(double fill, string expected) =>
        Assert.Equal(expected, OnePageFitter.FormatFill(fill));
}
