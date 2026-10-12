using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Adaptation.Tests;

public sealed class ReviewStepTests
{
    [Fact]
    public async Task Execute_ReviewRequired_RequestsPause()
    {
        using var workDir = new TempDirectory();
        var context = new PipelineContext
        {
            JobId = Core.Jobs.JobId.New(),
            Request = TestData.Request() with { ReviewRequired = true },
            WorkDir = workDir.Directory,
        };
        var step = new ReviewStep();

        await step.ExecuteAsync(context, TestContext.Current.CancellationToken);

        step.ShouldBeAssignableTo<IPipelineCheckpoint>();
        step.Name.ShouldBe("review");
        step.Reads.ShouldBe([ArtifactKeys.AdaptedCv]);
        step.Writes.ShouldBe([ArtifactKeys.AdaptedCv]);
        context.PauseRequested.ShouldBeTrue();
        context.PauseMessage.ShouldBe(ReviewStep.AwaitingMessage);
    }

    [Fact]
    public async Task Execute_NoReview_PassesThrough()
    {
        using var workDir = new TempDirectory();
        var context = TestData.Context(workDir.Directory);

        await new ReviewStep().ExecuteAsync(context, TestContext.Current.CancellationToken);

        context.PauseRequested.ShouldBeFalse();
    }
}
