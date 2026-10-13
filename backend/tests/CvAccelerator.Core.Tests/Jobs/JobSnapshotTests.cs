using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Core.Tests.Jobs;

public sealed class JobSnapshotTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly AdaptationRequest Request = new("vacancy", new CvDocument(), "claude", "sonnet");

    [Fact]
    public void CreateQueued_HasPendingSteps()
    {
        var id = JobId.New();

        var snapshot = JobSnapshot.CreateQueued(id, Request, ["adapt", "render-latex"], T0);

        snapshot.Id.ShouldBe(id);
        snapshot.Status.ShouldBe(JobStatus.Queued);
        snapshot.CreatedAt.ShouldBe(T0);
        snapshot.AgentId.ShouldBe("claude");
        snapshot.ModelId.ShouldBe("sonnet");
        snapshot.CurrentStep.ShouldBeNull();
        snapshot.StartedAt.ShouldBeNull();
        snapshot.Steps.ShouldBe(
        [
            new JobStepSnapshot("adapt", JobStepStatus.Pending, null, null, null),
            new JobStepSnapshot("render-latex", JobStepStatus.Pending, null, null, null),
        ]);
    }

    [Fact]
    public void Apply_StepLifecycle_UpdatesStepsAndCurrentStep()
    {
        var snapshot = JobSnapshot.CreateQueued(JobId.New(), Request, ["adapt", "render-latex"], T0);

        var started = snapshot.Apply(new StepProgress("adapt", StepState.Started), T0.AddSeconds(1));
        started.CurrentStep.ShouldBe("adapt");
        started.Steps[0].ShouldBe(new JobStepSnapshot("adapt", JobStepStatus.Running, T0.AddSeconds(1), null, null));
        started.Steps[1].Status.ShouldBe(JobStepStatus.Pending);

        var running = started.Apply(new StepProgress("adapt", StepState.Running, "waiting for LLM"), T0.AddSeconds(2));
        running.CurrentStep.ShouldBe("adapt");
        running.Steps[0].Status.ShouldBe(JobStepStatus.Running);
        running.Steps[0].Message.ShouldBe("waiting for LLM");

        var succeeded = running.Apply(
            new StepProgress("adapt", StepState.Succeeded, Elapsed: TimeSpan.FromSeconds(3)), T0.AddSeconds(4));
        succeeded.CurrentStep.ShouldBeNull();
        succeeded.Steps[0].ShouldBe(
            new JobStepSnapshot("adapt", JobStepStatus.Succeeded, T0.AddSeconds(1), T0.AddSeconds(4), "waiting for LLM"));

        var failed = succeeded
            .Apply(new StepProgress("render-latex", StepState.Started), T0.AddSeconds(5))
            .Apply(new StepProgress("render-latex", StepState.Failed, "bad template"), T0.AddSeconds(6));
        failed.CurrentStep.ShouldBeNull();
        failed.Steps[1].ShouldBe(
            new JobStepSnapshot("render-latex", JobStepStatus.Failed, T0.AddSeconds(5), T0.AddSeconds(6), "bad template"));
    }

    [Fact]
    public void Apply_Summary_KeptUntilStepRestarts()
    {
        var snapshot = JobSnapshot.CreateQueued(JobId.New(), Request, ["adapt"], T0)
            .Apply(new StepProgress("adapt", StepState.Started), T0)
            .Apply(new StepProgress("adapt", StepState.Running, "working"), T0)
            .Apply(new StepProgress("adapt", StepState.Running, Summary: "done: X"), T0)
            .Apply(new StepProgress("adapt", StepState.Succeeded), T0);

        snapshot.Steps[0].Summary.ShouldBe("done: X");
        snapshot.Steps[0].Message.ShouldBe("working");

        snapshot.Apply(new StepProgress("adapt", StepState.Started), T0).Steps[0].Summary.ShouldBeNull();
    }

    [Fact]
    public void Apply_DoesNotChangeJobStatusOrMutateOriginal()
    {
        var snapshot = JobSnapshot.CreateQueued(JobId.New(), Request, ["adapt"], T0);

        var updated = snapshot.Apply(new StepProgress("adapt", StepState.Started), T0);

        updated.Status.ShouldBe(JobStatus.Queued);
        snapshot.Steps[0].Status.ShouldBe(JobStepStatus.Pending);
        snapshot.CurrentStep.ShouldBeNull();
    }

    [Fact]
    public void Apply_UnknownStep_IsIgnored()
    {
        var snapshot = JobSnapshot.CreateQueued(JobId.New(), Request, ["adapt"], T0);

        snapshot.Apply(new StepProgress("other", StepState.Started), T0).ShouldBeSameAs(snapshot);
    }

    [Fact]
    public void JobId_TryParse()
    {
        var id = JobId.New();

        JobId.TryParse(id.ToString(), out var parsed).ShouldBeTrue();
        parsed.ShouldBe(id);
        JobId.TryParse(id.Value.ToString("D"), out parsed).ShouldBeTrue();
        parsed.ShouldBe(id);
        JobId.TryParse("nope", out _).ShouldBeFalse();
        JobId.TryParse(null, out _).ShouldBeFalse();
    }
}
