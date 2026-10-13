using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Workspaces;
using CvAccelerator.Infrastructure.Jobs;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Tests.Jobs;

public sealed class JobProcessorTests
{
    private static readonly AdaptationRequest Request = new("vacancy", new CvDocument(), "claude-code", "sonnet");

    private readonly InMemoryJobStore _store = new(Options.Create(new JobsOptions()), TimeProvider.System);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WorkspaceFailure_MarksJobFailedWithJobStep()
    {
        var id = await CreateJobAsync();
        var processor = CreateProcessor(new ThrowingWorkspaceFactory(), new FakeRunner(_ => PipelineResult.Success));

        await processor.ProcessAsync(id, Ct);

        var job = (await _store.GetAsync(id, Ct))!;
        job.Status.ShouldBe(JobStatus.Failed);
        job.Error!.Step.ShouldBe(JobProcessor.JobStepName);
        job.Error.Message.ShouldContain("disk is full");
        job.StartedAt.ShouldNotBeNull();
        job.FinishedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Success_StoresPdfAndFileName_ProgressAppliedInOrder()
    {
        var id = await CreateJobAsync();
        var adapted = new CvDocument { Meta = new CvMeta { TargetCompany = "Contoso" } };
        var runner = new FakeRunner(ctx =>
        {
            foreach (var step in new[] { "a", "b" })
            {
                ctx.Progress.Report(new StepProgress(step, StepState.Started));
                ctx.Progress.Report(new StepProgress(step, StepState.Succeeded));
            }

            ctx.Artifacts.Set(ArtifactKeys.AdaptedCv, adapted);
            ctx.Artifacts.Set(ArtifactKeys.Pdf, [1, 2, 3]);
            return PipelineResult.Success;
        });
        using var root = new TempDirectory();

        await CreateProcessor(new TempWorkspaceFactory(root.Path), runner).ProcessAsync(id, Ct);

        var job = (await _store.GetAsync(id, Ct))!;
        job.Status.ShouldBe(JobStatus.Succeeded);
        job.PdfFileName!.ShouldStartWith("cv-contoso-");
        job.CurrentStep.ShouldBeNull();
        job.Steps.ShouldAllBe(s => s.Status == JobStepStatus.Succeeded);
        (await _store.GetPdfAsync(id, Ct)).ShouldBe([1, 2, 3]);
        (await _store.GetResultCvAsync(id, Ct)).ShouldBeSameAs(adapted);
        Directory.EnumerateFileSystemEntries(root.Path).ShouldBeEmpty();
    }

    [Fact]
    public async Task PipelineFailure_StoresError()
    {
        var id = await CreateJobAsync();
        var error = new PipelineError("b", "boom", "details");
        using var root = new TempDirectory();

        await CreateProcessor(new TempWorkspaceFactory(root.Path), new FakeRunner(_ => PipelineResult.Failure(error)))
            .ProcessAsync(id, Ct);

        var job = (await _store.GetAsync(id, Ct))!;
        job.Status.ShouldBe(JobStatus.Failed);
        job.Error.ShouldBe(error);
        (await _store.GetPdfAsync(id, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Paused_StoresProposedCvAndAwaitsReview()
    {
        var id = await CreateJobAsync();
        var proposed = new CvDocument { Meta = new CvMeta { TargetCompany = "Contoso" } };
        using var root = new TempDirectory();
        var runner = new FakeRunner(ctx =>
        {
            ctx.Artifacts.Set(ArtifactKeys.AdaptedCv, proposed);
            return PipelineResult.Paused("b");
        });

        await CreateProcessor(new TempWorkspaceFactory(root.Path), runner).ProcessAsync(id, Ct);

        var job = (await _store.GetAsync(id, Ct))!;
        job.Status.ShouldBe(JobStatus.AwaitingReview);
        job.PausedAtStep.ShouldBe("b");
        job.CurrentStep.ShouldBe("b");
        job.ReviewRequestedAt.ShouldNotBeNull();
        job.FinishedAt.ShouldBeNull();
        (await _store.GetProposedCvAsync(id, Ct)).ShouldBeSameAs(proposed);
        Directory.EnumerateFileSystemEntries(root.Path).ShouldBeEmpty();
    }

    [Fact]
    public async Task Resumed_RunsAfterPausedStepWithApprovedCv()
    {
        var id = await CreateJobAsync();
        var startedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
        await _store.UpdateAsync(id, s => s with { StartedAt = startedAt, PausedAtStep = "a" }, Ct);
        var approved = new CvDocument { Meta = new CvMeta { TargetCompany = "Northwind" } };
        await _store.SaveApprovedCvAsync(id, approved, Ct);
        PipelineContext? seen = null;
        var runner = new FakeRunner(ctx =>
        {
            seen = ctx;
            ctx.Artifacts.Set(ArtifactKeys.Pdf, [1]);
            return PipelineResult.Success;
        });
        using var root = new TempDirectory();

        await CreateProcessor(new TempWorkspaceFactory(root.Path), runner).ProcessAsync(id, Ct);

        seen!.ResumeAfterStep.ShouldBe("a");
        var job = (await _store.GetAsync(id, Ct))!;
        job.Status.ShouldBe(JobStatus.Succeeded);
        job.StartedAt.ShouldBe(startedAt);
        job.PdfFileName!.ShouldStartWith("cv-northwind-");
        (await _store.GetResultCvAsync(id, Ct)).ShouldBeSameAs(approved);
    }

    [Fact]
    public async Task RunnerThrows_DoesNotPropagate()
    {
        var id = await CreateJobAsync();
        using var root = new TempDirectory();

        await CreateProcessor(
                new TempWorkspaceFactory(root.Path),
                new FakeRunner(_ => throw new PipelineConfigurationException("bad pipeline")))
            .ProcessAsync(id, Ct);

        var job = (await _store.GetAsync(id, Ct))!;
        job.Status.ShouldBe(JobStatus.Failed);
        job.Error!.Step.ShouldBe("job");
        job.Error.Message.ShouldContain("bad pipeline");
    }

    [Fact]
    public async Task UnknownJob_IsSkipped() =>
        await CreateProcessor(new ThrowingWorkspaceFactory(), new FakeRunner(_ => PipelineResult.Success))
            .ProcessAsync(JobId.New(), Ct);

    private async Task<JobId> CreateJobAsync()
    {
        var id = JobId.New();
        await _store.CreateAsync(JobSnapshot.CreateQueued(id, Request, ["a", "b"], DateTimeOffset.UtcNow), Request, Ct);
        return id;
    }

    private JobProcessor CreateProcessor(IWorkspaceFactory workspaces, IPipelineRunner runner) => new(
        new ChannelJobQueue(Options.Create(new JobsOptions())),
        _store,
        workspaces,
        runner,
        new PdfFileNameBuilder(TimeProvider.System),
        new RunningJobs(),
        Options.Create(new JobsOptions()),
        TimeProvider.System,
        NullLogger<JobProcessor>.Instance);

    private sealed class FakeRunner(Func<PipelineContext, PipelineResult> run) : IPipelineRunner
    {
        public IReadOnlyList<string> StepNames { get; } = ["a", "b"];

        public void Validate()
        {
        }

        public Task<PipelineResult> RunAsync(PipelineContext context, CancellationToken cancellationToken) =>
            Task.FromResult(run(context));
    }

    private sealed class ThrowingWorkspaceFactory : IWorkspaceFactory
    {
        public Task<IJobWorkspace> CreateAsync(JobId jobId, CancellationToken ct = default) =>
            throw new IOException("disk is full");
    }

    private sealed class TempWorkspaceFactory(string root) : IWorkspaceFactory
    {
        public Task<IJobWorkspace> CreateAsync(JobId jobId, CancellationToken ct = default) =>
            Task.FromResult<IJobWorkspace>(new Workspace(Directory.CreateDirectory(Path.Combine(root, jobId.ToString()))));

        private sealed class Workspace(DirectoryInfo directory) : IJobWorkspace
        {
            public DirectoryInfo Directory { get; } = directory;

            public ValueTask DisposeAsync()
            {
                Directory.Delete(recursive: true);
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("cvacc-processor-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
