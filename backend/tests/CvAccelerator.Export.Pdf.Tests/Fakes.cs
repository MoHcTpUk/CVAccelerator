using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Rendering;

namespace CvAccelerator.Export.Pdf.Tests;

internal sealed class FakeRenderer : ILatexRenderer
{
    public List<LayoutOptions> Layouts { get; } = [];

    public LatexDocument Render(CvDocument cv, LayoutOptions layout)
    {
        Layouts.Add(layout);
        return new LatexDocument($"tex:{layout.FontSizePt}", "/assets", layout);
    }
}

/// <summary>Returns PDFs with the given page counts in order; an <see cref="Exception"/> entry is thrown instead.</summary>
internal sealed class FakeCompiler(params object[] results) : ILatexCompiler
{
    public List<LatexDocument> Documents { get; } = [];

    public Task<byte[]> CompileAsync(LatexDocument document, DirectoryInfo outputDirectory, CancellationToken ct)
    {
        Documents.Add(document);
        var result = results[Math.Min(Documents.Count, results.Length) - 1];
        return result switch
        {
            Exception ex => Task.FromException<byte[]>(ex),
            int pages => Task.FromResult(TestPdf.Create(pages)),
            _ => throw new InvalidOperationException($"Unexpected result {result}"),
        };
    }
}

internal sealed class FakeProcessRunner(Func<ProcessSpec, ProcessResult> handler) : IProcessRunner
{
    public List<ProcessSpec> Specs { get; } = [];

    public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct = default)
    {
        Specs.Add(spec);
        return Task.FromResult(handler(spec));
    }
}

internal sealed class RecordingProgress<T> : IProgress<T>
{
    public List<T> Values { get; } = [];

    public void Report(T value) => Values.Add(value);
}
