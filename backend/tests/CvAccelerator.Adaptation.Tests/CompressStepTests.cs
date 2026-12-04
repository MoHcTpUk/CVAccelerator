using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CvAccelerator.Adaptation.Tests;

/// <summary>The "compress" step inside a pipeline: fake "adapt" → "compress" → fake "review".</summary>
public sealed class CompressStepTests
{
    private const int Limit = 100;

    [Fact]
    public async Task Long_cv_reaches_review_compressed()
    {
        var llm = new ScriptedLlm(new LlmResponse(CvJson.Serialize(CvCompressorTests.CvOfLength(95)), "- **Навыки** — объединены"));
        var review = new CapturingReview();
        var progress = new List<StepProgress>();

        var result = await Run(CvCompressorTests.CvOfLength(150), llm, review, progress);

        Assert.True(result.Succeeded);
        Assert.Single(llm.Requests);
        Assert.Equal(95, CvTextLength.Count(review.Cv!));
        var last = progress.Last(p => p.Step == CompressStep.StepName && p.State == StepState.Running);
        Assert.Equal("Сжато: 150 → 95 / 100", last.Message);
        Assert.Contains("150 → 95", last.Summary);
    }

    [Fact]
    public async Task Short_cv_reaches_review_without_llm()
    {
        var llm = new ScriptedLlm();
        var review = new CapturingReview();
        var progress = new List<StepProgress>();
        var cv = CvOfLength(90);

        await Run(cv, llm, review, progress);

        Assert.Empty(llm.Requests);
        Assert.Same(cv, review.Cv);
        Assert.Contains(progress, p => p.Step == CompressStep.StepName && p.Message == "Длина 90 / 100, сжатие не требуется");
    }

    [Fact]
    public async Task Cv_still_too_long_goes_on_with_a_warning()
    {
        var llm = new ScriptedLlm(
            new LlmResponse(CvJson.Serialize(CvOfLength(130))),
            new LlmResponse(CvJson.Serialize(CvOfLength(120))));
        var review = new CapturingReview();
        var progress = new List<StepProgress>();

        var result = await Run(CvOfLength(150), llm, review, progress);

        Assert.True(result.Succeeded);
        Assert.Equal(120, CvTextLength.Count(review.Cv!));
        Assert.Contains(progress, p => p.Step == CompressStep.StepName && p.Message?.StartsWith("⚠️ CV длиннее лимита: 120 / 100", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Required_skills_from_adapt_reach_the_prompt()
    {
        var llm = new ScriptedLlm(new LlmResponse(CvJson.Serialize(CvOfLength(95))));
        var keywords = new JobKeywords { RequiredSkills = ["Kubernetes"] };

        await Run(CvOfLength(150), llm, new CapturingReview(), [], keywords);

        Assert.Contains("\"Kubernetes\"", llm.Requests[0].Prompt);
    }

    [Fact]
    public async Task Unselected_skill_brought_back_by_compression_is_removed_from_skills()
    {
        var compressed = CvOfLength(95) with
        {
            Skills = [new CvSkill { Name = "Cloud", Keywords = ["Terraform", "Kubernetes"] }],
        };
        var llm = new ScriptedLlm(new LlmResponse(CvJson.Serialize(compressed)));
        var review = new CapturingReview();
        var progress = new List<StepProgress>();
        var selection = new SkillSelection(["Terraform"], ["Kubernetes"], UnselectedAllowed: false);

        await Run(CvOfLength(150), llm, review, progress, new JobKeywords { RequiredSkills = ["Terraform", "Kubernetes"] }, selection);

        Assert.Equal(["Terraform"], review.Cv!.Skills![0].Keywords);
        Assert.Empty(review.Violations!);
        Assert.Contains("\"forbidden\"", llm.Requests[0].Prompt);
        Assert.Contains(progress, p => p.Step == CompressStep.StepName && p.Summary?.Contains("Удалены из навыков неотмеченные: Kubernetes", StringComparison.Ordinal) == true);
    }

    private static CvDocument CvOfLength(int length) => CvCompressorTests.CvOfLength(length);

    private static Task<PipelineResult> Run(
        CvDocument adapted,
        ILlmClient llm,
        CapturingReview review,
        List<StepProgress> progress,
        JobKeywords? keywords = null,
        SkillSelection? selection = null)
    {
        var compressor = new CvCompressor(TestPrompts.Builder(Limit), llm, TestPrompts.Options(Limit), NullLogger<CvCompressor>.Instance);
        IPipelineStep[] steps = [new FakeAdapt(adapted, keywords, selection), new CompressStep(compressor), review];
        var runner = new PipelineRunner(
            steps,
            Options.Create(new PipelineOptions { Steps = ["adapt", "compress", "review"], RequiredArtifacts = ["adapted-cv"] }),
            NullLogger<PipelineRunner>.Instance);

        var context = new PipelineContext
        {
            JobId = JobId.New(),
            Request = new AdaptationRequest("We need C#", new CvDocument(), "fake", null, "model"),
            WorkDir = Directory.CreateTempSubdirectory("compress-step-tests"),
            Progress = new ListProgress(progress),
        };
        return runner.RunAsync(context, CancellationToken.None);
    }

    private sealed class FakeAdapt(CvDocument cv, JobKeywords? keywords, SkillSelection? selection) : IPipelineStep
    {
        public string Name => "adapt";

        public IReadOnlyCollection<ArtifactKey> Reads { get; } = [];

        public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.JobKeywords, ArtifactKeys.AdaptedCv];

        public Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
        {
            context.Artifacts.Set(ArtifactKeys.AdaptedCv, cv);
            if (keywords is not null)
                context.Artifacts.Set(ArtifactKeys.JobKeywords, keywords);
            if (selection is not null)
                context.Artifacts.Set(ArtifactKeys.SkillSelection, selection);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturingReview : IPipelineStep
    {
        public CvDocument? Cv { get; private set; }

        public IReadOnlyList<SkillViolation>? Violations { get; private set; }

        public string Name => "review";

        public IReadOnlyCollection<ArtifactKey> Reads { get; } = [ArtifactKeys.AdaptedCv];

        public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.AdaptedCv];

        public Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
        {
            Cv = context.Artifacts.Get(ArtifactKeys.AdaptedCv);
            Violations = context.Artifacts.TryGet(ArtifactKeys.SkillViolations, out var violations) ? violations : null;
            return Task.CompletedTask;
        }
    }

    /// <summary>Synchronous, unlike <see cref="Progress{T}"/>.</summary>
    private sealed class ListProgress(List<StepProgress> items) : IProgress<StepProgress>
    {
        public void Report(StepProgress value) => items.Add(value);
    }
}
