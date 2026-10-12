using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;

namespace CvAccelerator.Rendering.Latex.Tests;

public sealed class RenderLatexStepTests
{
    [Fact]
    public void Step_DeclaresNameReadsAndWrites()
    {
        var step = new RenderLatexStep(new FakeRenderer());

        step.Name.ShouldBe("render-latex");
        step.Reads.ShouldBe([ArtifactKeys.AdaptedCv]);
        step.Writes.ShouldBe([ArtifactKeys.Latex]);
    }

    [Fact]
    public async Task ExecuteAsync_RendersAdaptedCvWithDefaultLayout()
    {
        var renderer = new FakeRenderer();
        var step = new RenderLatexStep(renderer);
        var cv = new CvDocument { Basics = new CvBasics { Name = "Adapted" } };
        var context = CreateContext();
        context.Artifacts.Set(ArtifactKeys.AdaptedCv, cv);

        await step.ExecuteAsync(context, TestContext.Current.CancellationToken);

        renderer.Calls.ShouldBe([(cv, LayoutOptions.Default)]);
        context.Artifacts.Get(ArtifactKeys.Latex).Source.ShouldBe("tex:Adapted");
    }

    [Fact]
    public async Task ExecuteAsync_WithRealRenderer_WritesLatexDocument()
    {
        var step = new RenderLatexStep(ScribanLatexRendererTests.CreateRenderer());
        var context = CreateContext();
        context.Artifacts.Set(ArtifactKeys.AdaptedCv, TestCv.LoadBaseCv());

        await step.ExecuteAsync(context, TestContext.Current.CancellationToken);

        var latex = context.Artifacts.Get(ArtifactKeys.Latex);
        latex.Source.ShouldContain(@"\name{Shmatkov Oleg}");
        latex.Layout.ShouldBe(LayoutOptions.Default);
    }

    private static PipelineContext CreateContext() => new()
    {
        JobId = JobId.New(),
        Request = new AdaptationRequest("vacancy", TestCv.LoadBaseCv(), "claude-code", "claude-sonnet-5-5"),
        WorkDir = new DirectoryInfo(Path.GetTempPath()),
    };

    private sealed class FakeRenderer : ILatexRenderer
    {
        public List<(CvDocument Cv, LayoutOptions Layout)> Calls { get; } = [];

        public LatexDocument Render(CvDocument cv, LayoutOptions layout)
        {
            Calls.Add((cv, layout));
            return new LatexDocument($"tex:{cv.Basics?.Name}", "/assets", layout);
        }
    }
}
