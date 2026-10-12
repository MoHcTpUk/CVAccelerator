using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Logging.Abstractions;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class ExportPdfStepTests
{
    [Fact]
    public void Step_DeclaresNameReadsAndWrites()
    {
        var step = CreateStep(new FakeCompiler(1));

        step.Name.ShouldBe("export-pdf");
        step.Reads.ShouldBe([ArtifactKeys.AdaptedCv, ArtifactKeys.Latex]);
        step.Writes.ShouldBe([ArtifactKeys.Pdf]);
    }

    [Fact]
    public async Task ExecuteAsync_CompilesInLatexSubdirectoryAndWritesPdf()
    {
        var workDir = Directory.CreateTempSubdirectory("cvacc-step-");
        try
        {
            var dirs = new List<string>();
            var compiler = new DirectoryRecordingCompiler(dirs);
            var progress = new RecordingProgress<StepProgress>();
            var context = new PipelineContext
            {
                JobId = JobId.New(),
                Request = new AdaptationRequest("vacancy", new CvDocument(), "claude-code", "claude-sonnet-5-5"),
                WorkDir = workDir,
                Progress = progress,
            };
            context.Artifacts.Set(ArtifactKeys.AdaptedCv, new CvDocument());
            context.Artifacts.Set(ArtifactKeys.Latex, new LatexDocument("tex", "/assets", LayoutOptions.Default));

            await CreateStep(compiler).ExecuteAsync(context, TestContext.Current.CancellationToken);

            dirs.ShouldBe([Path.Combine(workDir.FullName, "latex")]);
            new PdfInspector().GetPageCount(context.Artifacts.Get(ArtifactKeys.Pdf)).ShouldBe(1);
            progress.Values.ShouldHaveSingleItem().State.ShouldBe(StepState.Running);
        }
        finally
        {
            workDir.Delete(recursive: true);
        }
    }

    private static ExportPdfStep CreateStep(ILatexCompiler compiler) =>
        new(OnePageFitterTests.CreateFitter(new FakeRenderer(), compiler), NullLogger<ExportPdfStep>.Instance);

    private sealed class DirectoryRecordingCompiler(List<string> directories) : ILatexCompiler
    {
        public Task<byte[]> CompileAsync(LatexDocument document, DirectoryInfo outputDirectory, CancellationToken ct)
        {
            directories.Add(outputDirectory.FullName);
            return Task.FromResult(TestPdf.Create(1));
        }
    }
}
