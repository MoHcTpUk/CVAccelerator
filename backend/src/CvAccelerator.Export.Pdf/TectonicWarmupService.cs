using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf;

/// <summary>
/// Compiles a small template document in the background on startup so that Tectonic downloads the packages
/// before the first job. Failures are logged as warnings and never stop the application.
/// </summary>
public sealed partial class TectonicWarmupService(
    ILatexRenderer renderer,
    ILatexCompiler compiler,
    IOptions<TectonicOptions> options,
    ILogger<TectonicWarmupService> logger) : BackgroundService
{
    internal static readonly CvDocument WarmupCv = new()
    {
        Basics = new CvBasics { Name = "Warm Up", Summary = "Warm-up document." },
        Work = [new CvWork { Position = "Engineer", Name = "Company", StartDate = "2020", Highlights = ["Item."] }],
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.WarmUpOnStartup)
            return;

        var directory = Directory.CreateTempSubdirectory("cvacc-tectonic-warmup-");
        try
        {
            var started = TimeProvider.System.GetTimestamp();
            var document = renderer.Render(WarmupCv, LayoutOptions.Default);
            await compiler.CompileAsync(document, directory, stoppingToken).ConfigureAwait(false);
            LogWarmedUp((long)TimeProvider.System.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            LogWarmupFailed(ex);
        }
        finally
        {
            try
            {
                directory.Delete(recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Tectonic package cache warmed up in {ElapsedMs} ms")]
    private partial void LogWarmedUp(long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tectonic warm-up failed")]
    private partial void LogWarmupFailed(Exception exception);
}
