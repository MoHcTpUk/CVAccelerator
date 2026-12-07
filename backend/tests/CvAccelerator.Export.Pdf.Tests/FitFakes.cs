using System.Runtime.CompilerServices;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf.Tests;

/// <summary>Pages and page fill of a compiled layout.</summary>
internal readonly record struct PageModel(int Pages, double Fill);

/// <summary>
/// A document of <paramref name="lines"/> lines of baselineskip height: it fits while the lines fit into the text
/// area (A4 height minus the top and bottom margins), the fill is their share of it; justification fills the page.
/// </summary>
internal static class LineModel
{
    public static Func<LayoutOptions, PageModel> Of(int lines) => layout =>
    {
        var content = (double)(layout.BaselineSkipPt * lines);
        var capacity = 842 - 2 * 72 * (double)layout.MarginIn;
        return content > capacity
            ? new PageModel(2, 1)
            : new PageModel(1, layout.FlushBottom ? 1 : content / capacity);
    };
}

internal sealed class FakeRenderer : ILatexRenderer
{
    public LatexDocument Render(CvDocument cv, LayoutOptions layout) => new("", "", layout);
}

/// <summary>Compiles to a unique byte array per call; <see cref="FakeInspector"/> reads the model of its layout.</summary>
internal sealed class FakeCompiler(Func<LayoutOptions, PageModel> model) : ILatexCompiler
{
    private readonly ConditionalWeakTable<byte[], LayoutOptions> _layouts = new();

    public List<LayoutOptions> Compiled { get; } = [];

    public Func<LayoutOptions, PageModel> Model => model;

    public Task<byte[]> CompileAsync(LatexDocument document, DirectoryInfo outputDirectory, CancellationToken ct)
    {
        var pdf = new byte[] { (byte)Compiled.Count };
        _layouts.Add(pdf, document.Layout);
        Compiled.Add(document.Layout);
        return Task.FromResult(pdf);
    }

    public LayoutOptions LayoutOf(byte[] pdf) => _layouts.TryGetValue(pdf, out var layout)
        ? layout
        : throw new InvalidOperationException("Unknown PDF.");
}

internal sealed class FakeInspector(FakeCompiler compiler) : IPdfInspector
{
    public int GetPageCount(byte[] pdf) => compiler.Model(compiler.LayoutOf(pdf)).Pages;

    public bool IsA4(byte[] pdf) => true;

    public double GetFill(byte[] pdf, decimal marginIn) => compiler.Model(compiler.LayoutOf(pdf)).Fill;
}

internal sealed class ListProgress : IProgress<StepProgress>
{
    public List<string> Messages { get; } = [];

    public void Report(StepProgress value) => Messages.Add(value.Message ?? "");
}

internal static class Fitters
{
    public static (OnePageFitter Fitter, FakeCompiler Compiler) Create(
        Func<LayoutOptions, PageModel> model,
        int maxAttempts = 12,
        double targetFill = 0.95)
    {
        var compiler = new FakeCompiler(model);
        var fitter = new OnePageFitter(
            new FakeRenderer(),
            compiler,
            new FakeInspector(compiler),
            [new CompactSpacingStrategy(), new ShrinkMarginsStrategy(), new ShrinkFontStrategy()],
            Options.Create(new FitOptions { MaxAttempts = maxAttempts, TargetFill = targetFill }),
            NullLogger<OnePageFitter>.Instance);
        return (fitter, compiler);
    }

    public static Task<FitResult> FitAsync(this OnePageFitter fitter, ListProgress progress) => fitter.FitAsync(
        new CvDocument(),
        new LatexDocument("", "", LayoutOptions.Default),
        new DirectoryInfo(Path.GetTempPath()),
        progress,
        CancellationToken.None);
}
