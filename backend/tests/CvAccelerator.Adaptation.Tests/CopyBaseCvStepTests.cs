using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Adaptation.Tests;

public sealed class CopyBaseCvStepTests
{
    [Fact]
    public async Task Execute_WritesBaseCvAsAdaptedCv()
    {
        using var workDir = new TempDirectory();
        var context = TestData.Context(workDir.Directory);
        var step = new CopyBaseCvStep();

        await step.ExecuteAsync(context, TestContext.Current.CancellationToken);

        step.Name.ShouldBe("copy-base-cv");
        step.Reads.ShouldBeEmpty();
        step.Writes.ShouldBe([ArtifactKeys.AdaptedCv]);
        context.Artifacts.Get(ArtifactKeys.AdaptedCv).ShouldBeSameAs(TestData.BaseCv);
    }
}
