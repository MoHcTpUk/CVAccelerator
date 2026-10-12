using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Core.Tests.Pipeline;

public sealed class PipelineRunnerTests
{
    private static readonly ArtifactKey<string> Latex = new("latex");

    [Fact]
    public async Task RunAsync_ExecutesStepsInConfiguredOrder()
    {
        var executed = new List<string>();
        var steps = new[]
        {
            new FakeStep("export-pdf", reads: [Latex], writes: [ArtifactKeys.Pdf], onExecute: (ctx, _) =>
            {
                executed.Add("export-pdf");
                ctx.Artifacts.Set(ArtifactKeys.Pdf, [1]);
            }),
            new FakeStep("adapt", writes: [ArtifactKeys.AdaptedCv], onExecute: (ctx, _) =>
            {
                executed.Add("adapt");
                ctx.Artifacts.Set(ArtifactKeys.AdaptedCv, ctx.Request.BaseCv);
            }),
            new FakeStep("render-latex", reads: [ArtifactKeys.AdaptedCv], writes: [Latex], onExecute: (ctx, _) =>
            {
                executed.Add("render-latex");
                ctx.Artifacts.Set(Latex, "tex");
            }),
        };
        var runner = CreateRunner(steps, ["adapt", "render-latex", "export-pdf"]);
        var context = CreateContext();

        var result = await runner.RunAsync(context, TestContext.Current.CancellationToken);

        result.ShouldBe(PipelineResult.Success);
        executed.ShouldBe(["adapt", "render-latex", "export-pdf"]);
        runner.StepNames.ShouldBe(["adapt", "render-latex", "export-pdf"]);
        context.Artifacts.Get(ArtifactKeys.Pdf).ShouldBe(new byte[] { 1 });
    }

    [Fact]
    public async Task RunAsync_PauseInCheckpoint_StopsAfterIt()
    {
        var executed = new List<string>();
        var progress = new RecordingProgress();
        var runner = CreateRunner(
            [
                new FakeStep("adapt", writes: [ArtifactKeys.AdaptedCv], onExecute: (ctx, _) => executed.Add("adapt")),
                new FakeCheckpoint("review", onExecute: (ctx, _) =>
                {
                    executed.Add("review");
                    ctx.RequestPause("waiting");
                }),
                new FakeStep("export-pdf", reads: [ArtifactKeys.AdaptedCv], writes: [ArtifactKeys.Pdf], onExecute: (_, _) => executed.Add("export-pdf")),
            ],
            ["adapt", "review", "export-pdf"]);

        var result = await runner.RunAsync(CreateContext(progress), TestContext.Current.CancellationToken);

        result.Succeeded.ShouldBeFalse();
        result.Error.ShouldBeNull();
        result.PausedAtStep.ShouldBe("review");
        executed.ShouldBe(["adapt", "review"]);
        progress.Items[^1].ShouldBe(new StepProgress("review", StepState.Running, "waiting"));
    }

    [Fact]
    public async Task RunAsync_PauseOutsideCheckpoint_Fails()
    {
        var runner = CreateRunner(
            [new FakeStep("adapt", writes: [ArtifactKeys.Pdf], onExecute: (ctx, _) => ctx.RequestPause("waiting"))],
            ["adapt"]);

        var result = await runner.RunAsync(CreateContext(), TestContext.Current.CancellationToken);

        result.Succeeded.ShouldBeFalse();
        result.PausedAtStep.ShouldBeNull();
        result.Error!.Step.ShouldBe("adapt");
    }

    [Fact]
    public async Task RunAsync_ResumeAfterCheckpoint_SkipsStepsUpToIt()
    {
        var executed = new List<string>();
        var progress = new RecordingProgress();
        var runner = CreateRunner(
            [
                new FakeStep("adapt", writes: [ArtifactKeys.AdaptedCv], onExecute: (_, _) => executed.Add("adapt")),
                new FakeCheckpoint("review", onExecute: (_, _) => executed.Add("review")),
                new FakeStep("export-pdf", reads: [ArtifactKeys.AdaptedCv], writes: [ArtifactKeys.Pdf], onExecute: (_, _) => executed.Add("export-pdf")),
            ],
            ["adapt", "review", "export-pdf"]);
        var context = new PipelineContext
        {
            JobId = JobId.New(),
            Request = new AdaptationRequest("vacancy", new CvDocument(), "claude", "sonnet"),
            WorkDir = new DirectoryInfo(Path.GetTempPath()),
            Progress = progress,
            ResumeAfterStep = "review",
        };

        var result = await runner.RunAsync(context, TestContext.Current.CancellationToken);

        result.ShouldBe(PipelineResult.Success);
        executed.ShouldBe(["export-pdf"]);
        progress.Items.ShouldAllBe(p => p.Step == "export-pdf");
    }

    [Fact]
    public void Validate_StepAfterCheckpointReadsArtifactFromBeforeIt_Throws()
    {
        var latexBefore = new ArtifactKey<string>("early");
        var runner = CreateRunner(
            [
                new FakeStep("adapt", writes: [ArtifactKeys.AdaptedCv, latexBefore]),
                new FakeCheckpoint("review"),
                new FakeStep("export-pdf", reads: [latexBefore], writes: [ArtifactKeys.Pdf]),
            ],
            ["adapt", "review", "export-pdf"]);

        var ex = Should.Throw<PipelineConfigurationException>(runner.Validate);

        ex.Message.ShouldContain("'early'");
    }

    [Fact]
    public void Validate_ValidChain_DoesNotThrow()
    {
        var runner = CreateRunner(
            [new FakeStep("a", writes: [ArtifactKeys.AdaptedCv]), new FakeStep("b", reads: [ArtifactKeys.AdaptedCv], writes: [ArtifactKeys.Pdf])],
            ["a", "b"]);

        Should.NotThrow(runner.Validate);
    }

    [Fact]
    public void Validate_UnknownStep_Throws()
    {
        var runner = CreateRunner([new FakeStep("a", writes: [ArtifactKeys.Pdf])], ["a", "missing"]);

        var ex = Should.Throw<PipelineConfigurationException>(runner.Validate);

        ex.Message.ShouldContain("'missing'");
    }

    [Fact]
    public void Validate_DuplicateStepName_Throws()
    {
        var runner = CreateRunner(
            [new FakeStep("a", writes: [ArtifactKeys.Pdf]), new FakeStep("a", writes: [ArtifactKeys.Pdf])],
            ["a"]);

        var ex = Should.Throw<PipelineConfigurationException>(runner.Validate);

        ex.Message.ShouldContain("'a'");
        ex.Message.ShouldContain("more than once");
    }

    [Fact]
    public void Validate_ReadOfArtifactNotWrittenBefore_ThrowsWithStepAndArtifact()
    {
        var runner = CreateRunner(
            [
                new FakeStep("render-latex", reads: [ArtifactKeys.AdaptedCv], writes: [Latex]),
                new FakeStep("adapt", writes: [ArtifactKeys.AdaptedCv]),
                new FakeStep("export-pdf", reads: [Latex], writes: [ArtifactKeys.Pdf]),
            ],
            ["render-latex", "adapt", "export-pdf"]);

        var ex = Should.Throw<PipelineConfigurationException>(runner.Validate);

        ex.Message.ShouldContain("'render-latex'");
        ex.Message.ShouldContain("'adapted-cv'");
    }

    [Fact]
    public void Validate_RequiredArtifactNotProduced_Throws()
    {
        var runner = CreateRunner([new FakeStep("adapt", writes: [ArtifactKeys.AdaptedCv])], ["adapt"]);

        var ex = Should.Throw<PipelineConfigurationException>(runner.Validate);

        ex.Message.ShouldContain("'pdf'");
    }

    [Fact]
    public void Validate_CustomRequiredArtifacts_AreChecked()
    {
        var runner = CreateRunner(
            [new FakeStep("adapt", writes: [ArtifactKeys.AdaptedCv])],
            ["adapt"],
            requiredArtifacts: ["adapted-cv"]);

        Should.NotThrow(runner.Validate);
    }

    [Fact]
    public async Task RunAsync_ReportsProgressSequence()
    {
        var step = new FakeStep("adapt", writes: [ArtifactKeys.Pdf], onExecute: (ctx, _) =>
            ctx.Progress.Report(new StepProgress("adapt", StepState.Running, "working")));
        var runner = CreateRunner([step], ["adapt"]);
        var progress = new RecordingProgress();

        var result = await runner.RunAsync(CreateContext(progress), TestContext.Current.CancellationToken);

        result.Succeeded.ShouldBeTrue();
        progress.Items.Select(p => p.State).ShouldBe([StepState.Started, StepState.Running, StepState.Succeeded]);
        progress.Items.ShouldAllBe(p => p.Step == "adapt");
        progress.Items[^1].Elapsed.ShouldNotBeNull();
    }

    [Fact]
    public async Task RunAsync_PipelineException_StopsAndReturnsError()
    {
        var secondExecuted = false;
        var runner = CreateRunner(
            [
                new FakeStep("adapt", writes: [ArtifactKeys.AdaptedCv], onExecute: (_, _) =>
                    throw new TestPipelineException("adapt", "LLM не ответил", "stderr text")),
                new FakeStep("export-pdf", reads: [ArtifactKeys.AdaptedCv], writes: [ArtifactKeys.Pdf], onExecute: (_, _) =>
                    secondExecuted = true),
            ],
            ["adapt", "export-pdf"]);
        var progress = new RecordingProgress();

        var result = await runner.RunAsync(CreateContext(progress), TestContext.Current.CancellationToken);

        result.Succeeded.ShouldBeFalse();
        result.Error.ShouldBe(new PipelineError("adapt", "LLM не ответил", "stderr text"));
        secondExecuted.ShouldBeFalse();
        progress.Items.Select(p => (p.Step, p.State)).ShouldBe([("adapt", StepState.Started), ("adapt", StepState.Failed)]);
        progress.Items[^1].Message.ShouldBe("LLM не ответил");
    }

    [Fact]
    public async Task RunAsync_UnexpectedException_IsWrapped()
    {
        var runner = CreateRunner(
            [new FakeStep("render-latex", writes: [ArtifactKeys.Pdf], onExecute: (_, _) => throw new InvalidOperationException("boom"))],
            ["render-latex"]);

        var result = await runner.RunAsync(CreateContext(), TestContext.Current.CancellationToken);

        result.Succeeded.ShouldBeFalse();
        result.Error!.Step.ShouldBe("render-latex");
        result.Error.Message.ShouldBe("Внутренняя ошибка шага 'render-latex': boom");
        result.Error.Details.ShouldNotBeNull();
        result.Error.Details.ShouldContain(nameof(InvalidOperationException));
        result.Error.Details.ShouldContain(nameof(FakeStep));
    }

    [Fact]
    public async Task RunAsync_Cancelled_ReturnsCancelledError()
    {
        using var cts = new CancellationTokenSource();
        var secondExecuted = false;
        var runner = CreateRunner(
            [
                new FakeStep("adapt", writes: [ArtifactKeys.AdaptedCv], onExecute: (_, ct) =>
                {
                    cts.Cancel();
                    ct.ThrowIfCancellationRequested();
                }),
                new FakeStep("export-pdf", writes: [ArtifactKeys.Pdf], onExecute: (_, _) => secondExecuted = true),
            ],
            ["adapt", "export-pdf"]);

        var result = await runner.RunAsync(CreateContext(), cts.Token);

        result.Succeeded.ShouldBeFalse();
        result.Error.ShouldBe(new PipelineError("adapt", "Выполнение отменено", null));
        secondExecuted.ShouldBeFalse();
    }

    /// <summary>Regression (part 8, E12): Ctrl+C during a step was logged as Error with a full stack trace.</summary>
    [Fact]
    public async Task RunAsync_Cancelled_LogsWarningWithoutException()
    {
        using var cts = new CancellationTokenSource();
        var logger = new RecordingLogger();
        var runner = CreateRunner(
            [
                new FakeStep("adapt", writes: [ArtifactKeys.Pdf], onExecute: (_, ct) =>
                {
                    cts.Cancel();
                    ct.ThrowIfCancellationRequested();
                }),
            ],
            ["adapt"],
            logger: logger);

        await runner.RunAsync(CreateContext(), cts.Token);

        var entry = logger.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Warning);
        entry.Exception.ShouldBeNull();
        entry.Message.ShouldStartWith("Step adapt cancelled");
    }

    [Fact]
    public async Task RunAsync_StepFailure_LogsErrorWithException()
    {
        var logger = new RecordingLogger();
        var runner = CreateRunner(
            [new FakeStep("adapt", writes: [ArtifactKeys.Pdf], onExecute: (_, _) => throw new InvalidOperationException("boom"))],
            ["adapt"],
            logger: logger);

        await runner.RunAsync(CreateContext(), TestContext.Current.CancellationToken);

        var entry = logger.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Error);
        entry.Exception.ShouldBeOfType<InvalidOperationException>();
    }

    private static PipelineRunner CreateRunner(
        IEnumerable<IPipelineStep> steps,
        List<string> stepNames,
        List<string>? requiredArtifacts = null,
        ILogger<PipelineRunner>? logger = null) =>
        new(
            steps,
            Options.Create(new PipelineOptions { Steps = stepNames, RequiredArtifacts = requiredArtifacts ?? ["pdf"] }),
            logger ?? NullLogger<PipelineRunner>.Instance);

    private sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

    /// <summary>Records every log entry of the runner.</summary>
    private sealed class RecordingLogger : ILogger<PipelineRunner>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
    }

    private static PipelineContext CreateContext(IProgress<StepProgress>? progress = null)
    {
        var context = new PipelineContext
        {
            JobId = JobId.New(),
            Request = new AdaptationRequest("vacancy", new CvDocument(), "claude", "sonnet"),
            WorkDir = new DirectoryInfo(Path.GetTempPath()),
        };

        return progress is null ? context : new PipelineContext
        {
            JobId = context.JobId,
            Request = context.Request,
            WorkDir = context.WorkDir,
            Progress = progress,
        };
    }

    private sealed class FakeStep(
        string name,
        IReadOnlyCollection<ArtifactKey>? reads = null,
        IReadOnlyCollection<ArtifactKey>? writes = null,
        Action<PipelineContext, CancellationToken>? onExecute = null) : IPipelineStep
    {
        public string Name { get; } = name;

        public IReadOnlyCollection<ArtifactKey> Reads { get; } = reads ?? [];

        public IReadOnlyCollection<ArtifactKey> Writes { get; } = writes ?? [];

        public Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
        {
            onExecute?.Invoke(context, cancellationToken);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCheckpoint(string name, Action<PipelineContext, CancellationToken>? onExecute = null)
        : IPipelineCheckpoint
    {
        public string Name { get; } = name;

        public IReadOnlyCollection<ArtifactKey> Reads { get; } = [ArtifactKeys.AdaptedCv];

        public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.AdaptedCv];

        public Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
        {
            onExecute?.Invoke(context, cancellationToken);
            return Task.CompletedTask;
        }
    }

    private sealed class TestPipelineException(string step, string message, string? details)
        : PipelineException(step, message, details);

    private sealed class RecordingProgress : IProgress<StepProgress>
    {
        public List<StepProgress> Items { get; } = [];

        public void Report(StepProgress value) => Items.Add(value);
    }
}
