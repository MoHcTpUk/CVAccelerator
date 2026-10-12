using System.Diagnostics;
using CvAccelerator.Adaptation;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Processes;
using CvAccelerator.Export.Pdf;
using CvAccelerator.Infrastructure.Processes;
using CvAccelerator.Rendering.Latex;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.Orca.Tests.Live;

/// <summary>
/// Real Orca + Claude Code: adapt samples/base-cv.json to samples/vacancy-example.txt, then render and export a PDF.
/// Runs only with CVACC_ORCA_LIVE=1 (Orca running, scripts/orca-setup-workspace.sh done); model — CVACC_ORCA_MODEL.
/// </summary>
[Trait("Category", "Live")]
public sealed class OrcaLiveTests
{
    private const string DefaultModel = "claude-haiku-4-5-20251001";

    /// <summary>Vacancy keywords absent from the base CV: at least one must appear in the adapted skills.</summary>
    private static readonly string[] NewVacancyKeywords = ["Kafka", "Terraform", "GitHub Actions"];

    [Fact]
    public async Task HealthCheck_IsHealthy()
    {
        SkipUnlessLive();
        await using var provider = BuildProvider(Model);

        var result = await provider.GetRequiredService<OrcaHealthCheck>()
            .CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        LiveLog.Write($"OrcaHealthCheck: {result.Status} — {result.Description}");
        result.Status.ShouldBe(HealthStatus.Healthy, result.Description);
    }

    [Fact]
    public async Task AdaptRenderExport_ProducesOnePagePdf_AndLeavesNoResources()
    {
        SkipUnlessLive();
        LiveLog.StartRecording();
        var ct = TestContext.Current.CancellationToken;
        var model = Model;
        await using var provider = BuildProvider(model);
        var cli = provider.GetRequiredService<OrcaCli>();
        var options = provider.GetRequiredService<IOptions<OrcaOptions>>().Value;

        var baseCv = CvJson.Parse(await File.ReadAllTextAsync(Sample("base-cv.json"), ct));
        var vacancy = await File.ReadAllTextAsync(Sample("vacancy-example.txt"), ct);
        var workDir = Directory.CreateTempSubdirectory("cvacc-orca-live-");
        var progress = new LoggingProgress();
        var context = new PipelineContext
        {
            JobId = JobId.New(),
            Request = new AdaptationRequest(vacancy, baseCv, "claude-code", model),
            WorkDir = workDir,
            Progress = progress,
        };
        LiveLog.Write($"Job {context.JobId}, model {model}");

        var steps = provider.GetServices<IPipelineStep>().ToDictionary(s => s.Name);
        var timings = new List<string>();
        try
        {
            foreach (var name in new[] { CvAdaptationStep.StepName, RenderLatexStep.StepName, ExportPdfStep.StepName })
            {
                var stopwatch = Stopwatch.StartNew();
                await steps[name].ExecuteAsync(context, ct);
                timings.Add($"{name} {stopwatch.Elapsed.TotalSeconds:0.0} s");
            }
        }
        finally
        {
            LiveLog.Write("Timings: " + string.Join(", ", timings));
            var results = Directory.CreateDirectory(Path.Combine(LiveLog.ResultsDirectory, context.JobId.ToString()));
            foreach (var file in Directory.EnumerateFiles(Path.Combine(workDir.FullName, "adapt")))
                File.Copy(file, Path.Combine(results.FullName, Path.GetFileName(file)), overwrite: true);
            if (context.Artifacts.TryGet(ArtifactKeys.Pdf, out var savedPdf))
                await File.WriteAllBytesAsync(Path.Combine(results.FullName, "cv.pdf"), savedPdf, CancellationToken.None);
            workDir.Delete(recursive: true);
            LiveLog.Write($"Artifacts: {results.FullName}");
        }

        // Adaptation quality.
        var adapted = context.Artifacts.Get(ArtifactKeys.AdaptedCv);
        adapted.Basics!.Name.ShouldBe(baseCv.Basics!.Name);
        adapted.Basics.Email.ShouldBe(baseCv.Basics.Email);
        adapted.Work!.Count.ShouldBe(baseCv.Work!.Count);
        adapted.Meta.ShouldNotBeNull().TargetCompany.ShouldNotBeNullOrWhiteSpace();
        var baseSkills = SkillTerms(baseCv);
        var adaptedSkills = SkillTerms(adapted);
        var added = NewVacancyKeywords
            .Where(k => adaptedSkills.Contains(k, StringComparison.OrdinalIgnoreCase) && !baseSkills.Contains(k, StringComparison.OrdinalIgnoreCase))
            .ToList();
        added.ShouldNotBeEmpty($"None of {string.Join(", ", NewVacancyKeywords)} added to skills: {adaptedSkills}");
        LiveLog.Write($"Target: {adapted.Meta!.TargetCompany} / {adapted.Meta.TargetPosition}; new skills: {string.Join(", ", added)}; " +
                      $"ATS keywords: {string.Join(", ", adapted.Meta.AtsKeywords ?? [])}");
        LiveLog.Write($"Summary: {adapted.Basics.Summary}");

        // One A4 page.
        var pdf = context.Artifacts.Get(ArtifactKeys.Pdf);
        var inspector = provider.GetRequiredService<PdfInspector>();
        inspector.GetPageCount(pdf).ShouldBe(1);
        inspector.IsA4(pdf).ShouldBeTrue();

        // Cleanup: no exchange folder, no terminals of the job, every new worker released.
        Directory.EnumerateDirectories(options.GetJobsPath(), context.JobId + "-*").ShouldBeEmpty();
        var terminalsLeft = await WaitForTerminalsClosedAsync(cli, options.GetWorktreeSelector(), ct);
        terminalsLeft.ShouldBeEmpty();
        var runId = LiveLog.Values("RunId").ShouldHaveSingleItem();
        var workers = await cli.ListWorkersAsync(runId, ct);
        LiveLog.Write($"Workers of {runId}: " + string.Join(", ", workers.Select(w => $"{w.DispatchId}={w.WorkerState}/{w.TerminalState}")));
        workers.ShouldNotBeEmpty();
        workers.ShouldAllBe(w => w.TerminalState == "released");
    }

    private static string Model => Environment.GetEnvironmentVariable("CVACC_ORCA_MODEL") is { Length: > 0 } model ? model : DefaultModel;

    private static void SkipUnlessLive() =>
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("CVACC_ORCA_LIVE") == "1",
            "Live Orca test: set CVACC_ORCA_LIVE=1 (Orca running, scripts/orca-setup-workspace.sh done).");

    /// <summary>Coordinator closing is asynchronous (1–3 s): poll the workspace's terminals for a while.</summary>
    private static async Task<IReadOnlyList<OrcaTerminal>> WaitForTerminalsClosedAsync(OrcaCli cli, string selector, CancellationToken ct)
    {
        IReadOnlyList<OrcaTerminal> terminals = [];
        for (var i = 0; i < 15; i++)
        {
            terminals = await cli.ListTerminalsAsync(selector, ct);
            if (terminals.Count == 0)
                break;
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        }

        LiveLog.Write($"Terminals left in the workspace: {terminals.Count}");
        return terminals;
    }

    private static string SkillTerms(CvDocument cv) =>
        string.Join(" | ", (cv.Skills ?? []).SelectMany(s => (s.Keywords ?? []).Prepend(s.Name ?? "")));

    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    private static ServiceProvider BuildProvider(string model)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Agents:0:id"] = "claude-code",
                ["Agents:0:displayName"] = "Claude Code",
                ["Agents:0:orcaAgentId"] = "claude",
                ["Agents:0:models:0"] = model,
                ["Latex:Tectonic:WarmUpOnStartup"] = "false",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(LiveLogger<>));
        services.AddSingleton<IProcessRunner, CliWrapProcessRunner>();
        services.AddCvAdaptation(configuration);
        services.AddOrcaLlmClient(configuration);
        services.AddLatexRendering(configuration);
        services.AddPdfExport(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    private sealed class LoggingProgress : IProgress<StepProgress>
    {
        public void Report(StepProgress value) => LiveLog.Write($"progress {value.Step} {value.State}: {value.Message}");
    }
}

internal sealed class LiveLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (state is IEnumerable<KeyValuePair<string, object?>> values)
            LiveLog.Record(values);

        if (IsEnabled(logLevel))
            LiveLog.Write($"[{logLevel}] {typeof(T).Name}: {formatter(state, exception)}{(exception is null ? "" : " — " + exception.Message)}");
    }
}

/// <summary>Test output plus TestResults/orca-live/live.log in the repository root.</summary>
internal static class LiveLog
{
    private static readonly Lock Sync = new();
    private static readonly AsyncLocal<List<KeyValuePair<string, object?>>> Recorded = new();

    public static string ResultsDirectory
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "backend", "CvAccelerator.slnx")))
                    return Directory.CreateDirectory(Path.Combine(dir.FullName, "TestResults", "orca-live")).FullName;
            }

            return Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "orca-live")).FullName;
        }
    }

    /// <summary>Structured log values of the current test (e.g. "RunId" from OrcaLlmClient).</summary>
    public static IReadOnlyList<string> Values(string name)
    {
        lock (Sync)
            return [.. (Recorded.Value ?? []).Where(v => v.Key == name).Select(v => v.Value?.ToString() ?? "").Distinct()];
    }

    /// <summary>Starts recording for the current async flow (child flows share the list, not the assignment).</summary>
    public static void StartRecording() => Recorded.Value = [];

    public static void Record(IEnumerable<KeyValuePair<string, object?>> values)
    {
        lock (Sync)
            Recorded.Value?.AddRange(values);
    }

    public static void Write(string message)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(message);
        lock (Sync)
            File.AppendAllText(Path.Combine(ResultsDirectory, "live.log"), $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
    }
}
