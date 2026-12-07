using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class ExportPdfStepTests
{
    [Fact]
    public async Task Last_progress_message_shows_the_page_fill()
    {
        var (fitter, compiler) = Fitters.Create(LineModel.Of(62));
        var step = new ExportPdfStep(fitter, compiler, new FakeInspector(compiler), NullLogger<ExportPdfStep>.Instance);
        var progress = new ListProgress();
        var context = Context(onePage: true, progress);

        await step.ExecuteAsync(context, CancellationToken.None);

        Assert.Contains("заполнено 100%", progress.Messages[^1], StringComparison.Ordinal);
        Assert.True(compiler.LayoutOf(context.Artifacts.Get(ArtifactKeys.Pdf)).FlushBottom);
    }

    [Fact]
    public async Task Without_the_one_page_limit_the_document_is_compiled_once_as_is()
    {
        var (fitter, compiler) = Fitters.Create(LineModel.Of(62));
        var step = new ExportPdfStep(fitter, compiler, new FakeInspector(compiler), NullLogger<ExportPdfStep>.Instance);
        var progress = new ListProgress();

        await step.ExecuteAsync(Context(onePage: false, progress), CancellationToken.None);

        var layout = Assert.Single(compiler.Compiled);
        Assert.Equal(LayoutOptions.Default, layout);
        Assert.Equal("Без подгонки под одну страницу: 2 стр.", Assert.Single(progress.Messages));
    }

    private static PipelineContext Context(bool onePage, ListProgress progress)
    {
        var context = new PipelineContext
        {
            JobId = JobId.New(),
            Request = new AdaptationRequest("vacancy", new CvDocument(), "fake", null, "model", OnePage: onePage),
            WorkDir = Directory.CreateTempSubdirectory("export-pdf-step-tests"),
            Progress = progress,
        };
        context.Artifacts.Set(ArtifactKeys.AdaptedCv, new CvDocument());
        context.Artifacts.Set(ArtifactKeys.Latex, new LatexDocument("", "", LayoutOptions.Default));
        return context;
    }
}
