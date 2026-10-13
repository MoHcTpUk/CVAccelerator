using CvAccelerator.Adaptation.Agents;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Processes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.Orca.Tests;

/// <summary>A temporary workers' folder, <see cref="FakeOrca"/> scripted for the success path and the client under test.</summary>
internal sealed class OrcaHarness : IDisposable
{
    public const string AdaptedJson = "{\"basics\":{\"name\":\"Alex Example\"}}";
    public const string VacancyText = "Northwind Health: Senior .NET Engineer. Kafka, Terraform. SECRET-VACANCY-MARKER";

    private readonly DirectoryInfo _workspace = Directory.CreateTempSubdirectory("cvacc-orca-ws-");

    public OrcaHarness()
    {
        Options = new OrcaOptions
        {
            WorkspacePath = _workspace.FullName,
            CommandTimeout = TimeSpan.FromSeconds(5),
            WaitSlice = TimeSpan.FromSeconds(1),
            IdleRecheckSlice = TimeSpan.FromMilliseconds(200),
            WorkerTimeout = TimeSpan.FromMinutes(1),
            CleanupTimeout = TimeSpan.FromSeconds(5),
            RemoveEnvironmentPrefixes = [.. OrcaOptions.DefaultRemoveEnvironmentPrefixes],
        };
        Directory.CreateDirectory(Path.Combine(_workspace.FullName, "jobs"));

        Orca
            .On("status", Fixtures.Read("status.json"))
            .On("terminal create", Fixtures.Read("terminal-create.json"))
            .On("orchestration run-create", Fixtures.Read("run-create.json"))
            .On("orchestration worker-start", Fixtures.Read("worker-start-ready.json"))
            .On("orchestration check", (spec, _) => Task.FromResult(Ok(
                spec.Arguments.Contains("--wait") ? WorkerDone() : Fixtures.Read("check-ack-empty.json"))))
            .On("orchestration worker-show", Fixtures.ForOurDispatch("worker-show-working.json"))
            .On("orchestration worker-read", Fixtures.ForOurDispatch("worker-read-bad-model.json"))
            .On("orchestration worker-stop", Fixtures.ForOurDispatch("worker-stop.json"))
            .On("orchestration worker-release", Fixtures.ForOurDispatch("worker-release.json"))
            .On("orchestration worker-abandon", Fixtures.ForOurDispatch("worker-abandon-user-owned.json"))
            .On("terminal close", Fixtures.Read("terminal-close.json"));
    }

    public FakeOrca Orca { get; } = new();

    public OrcaOptions Options { get; }

    public RecordingLogger<OrcaLlmClient> Logger { get; } = new();

    public RecordingProgress<string> Progress { get; } = new();

    public string Workspace => _workspace.FullName;

    public string JobsDirectory => Path.Combine(_workspace.FullName, "jobs");

    /// <summary>Report the fake worker writes to summary.md before its worker_done; <c>null</c> — writes nothing.</summary>
    public string? WorkerSummary { get; set; }

    /// <summary>Content the fake worker writes before its worker_done; <c>null</c> — writes nothing.</summary>
    public string? WorkerOutput { get; set; } = AdaptedJson;

    public OrcaCli Cli(IProcessRunner? runner = null) =>
        new(runner ?? Orca, Microsoft.Extensions.Options.Options.Create(Options), new RecordingLogger<OrcaCli>());

    public OrcaLlmClient Client() =>
        new(Cli(), Catalog(), Microsoft.Extensions.Options.Options.Create(Options), TimeProvider.System, Logger);

    public LlmRequest Request(string agentId = "claude-code", string modelId = "claude-sonnet-5-5") => new()
    {
        Prompt = "<!-- prompt: test v1 -->\nAdapt the CV.",
        Attachments = [new LlmAttachment("vacancy.txt", VacancyText), new LlmAttachment("base-cv.json", "{\"basics\":{}}")],
        OutputFileName = "adapted-cv.json",
        SummaryFileName = "summary.md",
        AgentId = agentId,
        ModelId = modelId,
        CorrelationId = "job-1",
        Progress = Progress,
    };

    public Task<LlmResponse> RunAsync(CancellationToken? ct = null) =>
        Client().CompleteAsync(Request(), ct ?? TestContext.Current.CancellationToken);

    /// <summary>The check answer with our worker_done; writes the output file first (the worker's side effect).</summary>
    public string WorkerDone(string fixture = "check-worker-done-succeeded.json")
    {
        if (WorkerOutput is not null && Orca.WorkerOutputPath is { } path)
            File.WriteAllText(path, WorkerOutput);
        if (WorkerSummary is not null && Orca.WorkerOutputPath is { } output)
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(output)!, "summary.md"), WorkerSummary);
        return Fixtures.ForOurDispatch(fixture);
    }

    public static ProcessResult Ok(string json, int exitCode = 0) => new(exitCode, json, "", TimeSpan.FromMilliseconds(5));

    public static IAgentCatalog Catalog() => new AgentCatalog(Microsoft.Extensions.Options.Options.Create(new AgentsOptions
    {
        Items =
        [
            new AgentDefinition
            {
                Id = "claude-code",
                DisplayName = "Claude Code",
                OrcaAgentId = "claude",
                Models = ["claude-sonnet-5-5", "claude-haiku-4-5-20251001"],
            },
        ],
    }));

    public void Dispose() => _workspace.Delete(recursive: true);
}

internal sealed class RecordingProgress<T> : IProgress<T>
{
    private readonly Lock _sync = new();
    private readonly List<T> _values = [];

    public IReadOnlyList<T> Values
    {
        get
        {
            lock (_sync)
                return [.. _values];
        }
    }

    public void Report(T value)
    {
        lock (_sync)
            _values.Add(value);
    }
}

internal sealed class RecordingLogger<T> : ILogger<T>
{
    private readonly Lock _sync = new();
    private readonly List<(LogLevel Level, string Message, Exception? Exception)> _entries = [];

    public IReadOnlyList<(LogLevel Level, string Message, Exception? Exception)> Entries
    {
        get
        {
            lock (_sync)
                return [.. _entries];
        }
    }

    public IReadOnlyList<string> Warnings => [.. Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message)];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_sync)
            _entries.Add((logLevel, formatter(state, exception), exception));
    }
}
