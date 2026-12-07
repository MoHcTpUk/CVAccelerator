#!/usr/bin/env dotnet
#:project ../backend/src/CvAccelerator.Rendering.Latex/CvAccelerator.Rendering.Latex.csproj
#:project ../backend/src/CvAccelerator.Export.Pdf/CvAccelerator.Export.Pdf.csproj
#:project ../backend/src/CvAccelerator.Infrastructure/CvAccelerator.Infrastructure.csproj
#:property PublishAot=false
#:package Microsoft.Extensions.Configuration@10.0.0
#:package Microsoft.Extensions.DependencyInjection@10.0.0
#:package Microsoft.Extensions.Logging.Console@10.0.0

// Renders a CV (JSON Resume) with a LaTeX template from templates/latex and compiles it to PDF as is: no LLM
// adaptation, the same renderer, Tectonic compiler and one-page fitting as the "render-latex" + "export-pdf" steps.
//
// Usage: dotnet run scripts/render-cv.cs -- [cv.json] [--template default] [--out <dir>] [--no-fit]
//   cv.json     CV to render (default: samples/base-cv.json)
//   --template  template folder in templates/latex (default: default)
//   --out       output directory (default: out/render/<cv file name>); gets cv.tex, the template assets and cv.pdf
//   --no-fit    compile the initial layout once, even if it takes more than one page
// Exit code: 0 — PDF written, 1 — render, compile or fit error, 2 — usage error.
//
// Templates are read from disk on every run. The build cache of `dotnet run file.cs` does not track sources of the
// referenced backend projects: after changing backend C# code run once with `dotnet run --no-cache scripts/render-cv.cs`.

using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Rendering;
using CvAccelerator.Export.Pdf;
using CvAccelerator.Infrastructure.Processes;
using CvAccelerator.Rendering.Latex;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var repoRoot = Path.GetFullPath(Path.Combine(
    AppContext.GetData("EntryPointFileDirectoryPath") as string ?? Directory.GetCurrentDirectory(), ".."));

string? cvPath = null;
string? outDir = null;
var template = "default";
var fit = true;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--template" when i + 1 < args.Length:
            template = args[++i];
            break;
        case "--out" when i + 1 < args.Length:
            outDir = args[++i];
            break;
        case "--no-fit":
            fit = false;
            break;
        case var arg when !arg.StartsWith("--", StringComparison.Ordinal) && cvPath is null:
            cvPath = arg;
            break;
        default:
            return Usage($"Unknown or incomplete option: {args[i]}");
    }
}

cvPath = Path.GetFullPath(cvPath ?? Path.Combine(repoRoot, "samples", "base-cv.json"));
if (!File.Exists(cvPath))
{
    Console.Error.WriteLine($"CV file not found: {cvPath}");
    return 2;
}

var templatesRoot = Path.Combine(repoRoot, "templates", "latex");
if (!Directory.Exists(Path.Combine(templatesRoot, template)))
    return Usage($"Template not found: {Path.Combine(templatesRoot, template)}");

var output = new DirectoryInfo(Path.GetFullPath(outDir ?? Path.Combine(repoRoot, "out", "render", Path.GetFileNameWithoutExtension(cvPath))));
output.Create();

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Latex:TemplatesRoot"] = templatesRoot,
        ["Latex:Template"] = template,
    })
    .Build();

await using var services = new ServiceCollection()
    .AddLogging(logging => logging.AddSimpleConsole(o => o.SingleLine = true))
    .AddSingleton<IProcessRunner, CliWrapProcessRunner>()
    .AddLatexRendering(configuration)
    .AddPdfExport(configuration)
    .BuildServiceProvider();

try
{
    var cv = CvJson.Parse(await File.ReadAllTextAsync(cvPath));
    var document = services.GetRequiredService<ILatexRenderer>().Render(cv, LayoutOptions.Default);

    byte[] pdf;
    if (fit)
    {
        var result = await services.GetRequiredService<OnePageFitter>()
            .FitAsync(cv, document, output, new Progress<StepProgress>(), CancellationToken.None);
        pdf = result.Pdf;
        Console.WriteLine($"Attempts: {result.Attempts}; fill: {result.Fill:P1}; layout: {FormatLayout(result.Layout)}");
    }
    else
    {
        pdf = await services.GetRequiredService<ILatexCompiler>().CompileAsync(document, output, CancellationToken.None);
    }

    // The fitter leaves the last attempt in the directory; rewrite cv.pdf so it always matches the reported result.
    var pdfPath = Path.Combine(output.FullName, TectonicCompiler.PdfFileName);
    await File.WriteAllBytesAsync(pdfPath, pdf);

    Console.WriteLine($"Pages:    {services.GetRequiredService<IPdfInspector>().GetPageCount(pdf)}");
    Console.WriteLine($"LaTeX:    {Path.Combine(output.FullName, TectonicCompiler.SourceFileName)}");
    Console.WriteLine($"PDF:      {pdfPath}");
    return 0;
}
catch (PipelineException ex)
{
    Console.Error.WriteLine($"ERROR [{ex.Step}]: {ex.Message}");
    if (!string.IsNullOrWhiteSpace(ex.Details))
        Console.Error.WriteLine(ex.Details);
    if (ex is OnePageFitException)
        Console.Error.WriteLine("Hint: --no-fit compiles the initial layout without the one-page limit.");
    return 1;
}

static string FormatLayout(LayoutOptions l) =>
    $"font {l.FontSizePt}pt, line spacing {l.LineSpacing}, margins {l.MarginIn}in, flush bottom {l.FlushBottom}";

static int Usage(string error)
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine("Usage: dotnet run scripts/render-cv.cs -- [cv.json] [--template default] [--out <dir>] [--no-fit]");
    return 2;
}
