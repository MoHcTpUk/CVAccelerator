using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Rendering;
using CvAccelerator.Infrastructure.Processes;
using CvAccelerator.Rendering.Latex;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Export.Pdf.Tests.Integration;

/// <summary>Real render-latex + export-pdf services wired with the production registration methods.</summary>
internal sealed class PdfExportServices : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly DirectoryInfo _workDir = Directory.CreateTempSubdirectory("cvacc-export-it-");

    public PdfExportServices(IDictionary<string, string?>? settings = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Latex:Tectonic:WarmUpOnStartup"] = "false",
            })
            .AddInMemoryCollection(settings ?? new Dictionary<string, string?>())
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(TestOutputLogger<>));
        services.AddSingleton<IProcessRunner, CliWrapProcessRunner>();
        services.AddLatexRendering(configuration);
        services.AddPdfExport(configuration);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public DirectoryInfo WorkDir => _workDir;

    public T Get<T>() where T : notnull => _provider.GetRequiredService<T>();

    public IPipelineStep Step(string name) => _provider.GetServices<IPipelineStep>().Single(s => s.Name == name);

    /// <summary>Runs render-latex and export-pdf for the CV; returns the PDF artifact.</summary>
    public async Task<byte[]> RunPipelineAsync(CvDocument cv, IProgress<StepProgress>? progress = null)
    {
        var context = new PipelineContext
        {
            JobId = JobId.New(),
            Request = new AdaptationRequest("vacancy", cv, "claude-code", "claude-sonnet-5-5"),
            WorkDir = _workDir,
            Progress = progress ?? new RecordingProgress<StepProgress>(),
        };
        context.Artifacts.Set(ArtifactKeys.AdaptedCv, cv);

        await Step("render-latex").ExecuteAsync(context, TestContext.Current.CancellationToken);
        await Step("export-pdf").ExecuteAsync(context, TestContext.Current.CancellationToken);

        return context.Artifacts.Get(ArtifactKeys.Pdf);
    }

    public Task<FitResult> FitAsync(CvDocument cv) =>
        Get<OnePageFitter>().FitAsync(
            cv,
            Get<ILatexRenderer>().Render(cv, LayoutOptions.Default),
            new DirectoryInfo(Path.Combine(_workDir.FullName, "latex")),
            new RecordingProgress<StepProgress>(),
            TestContext.Current.CancellationToken);

    public void Dispose()
    {
        _provider.Dispose();
        _workDir.Delete(recursive: true);
    }
}
