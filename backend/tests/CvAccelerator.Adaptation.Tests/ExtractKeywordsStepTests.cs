using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CvAccelerator.Adaptation.Tests;

public sealed class ExtractKeywordsStepTests
{
    private const string KeywordsJson =
        """{"role":"Dev","required_skills":["Go","Kubernetes"],"preferred_skills":["go","Kafka"],"keywords":[]}""";

    [Fact]
    public async Task No_vacancy_passes_without_llm()
    {
        var llm = new ScriptedLlm();
        var context = Context(vacancy: "", selectSkills: true);

        await Step(llm).ExecuteAsync(context, CancellationToken.None);

        Assert.Empty(llm.Requests);
        Assert.False(context.PauseRequested);
        Assert.False(context.Artifacts.Contains(ArtifactKeys.JobKeywords));
    }

    [Fact]
    public async Task Extraction_error_warns_without_pause_or_artifacts()
    {
        var progress = new List<StepProgress>();
        var context = Context(selectSkills: true, progress: progress);

        await Step(new ScriptedLlm(new InvalidOperationException("LLM is down"))).ExecuteAsync(context, CancellationToken.None);

        Assert.False(context.PauseRequested);
        Assert.False(context.Artifacts.Contains(ArtifactKeys.JobKeywords));
        Assert.False(context.Artifacts.Contains(ArtifactKeys.SkillSelection));
        Assert.Contains(progress, p => p.Message?.StartsWith(ExtractKeywordsStep.NotExtractedMessage, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Without_selection_keywords_pass_on_without_pause()
    {
        var context = Context(selectSkills: false);

        await Step(new ScriptedLlm(new LlmResponse(KeywordsJson))).ExecuteAsync(context, CancellationToken.None);

        Assert.False(context.PauseRequested);
        Assert.Equal(["Go", "Kubernetes"], context.Artifacts.Get(ArtifactKeys.JobKeywords).RequiredSkills);
        Assert.False(context.Artifacts.Contains(ArtifactKeys.SkillSelection));
    }

    [Fact]
    public async Task With_selection_the_pipeline_pauses_on_sanitized_keywords()
    {
        var context = Context(selectSkills: true);

        await Step(new ScriptedLlm(new LlmResponse(KeywordsJson))).ExecuteAsync(context, CancellationToken.None);

        Assert.True(context.PauseRequested);
        Assert.Equal(JobSnapshot.AwaitingSkillsMessage, context.PauseMessage);
        var keywords = context.Artifacts.Get(ArtifactKeys.JobKeywords);
        Assert.Equal(["Kafka"], keywords.PreferredSkills);
    }

    [Fact]
    public async Task Checked_in_cv_marks_are_saved_with_the_keywords_when_selecting()
    {
        const string answer = """
            {"required_skills":["Go",".NET","Kubernetes"],"preferred_skills":["go"],"keywords":[],
             "in_cv":[{"term":".net","evidence":"ASP.NET Core"},{"term":"Kubernetes","evidence":"Kubernetes"},
                      {"term":"Rust","evidence":"ASP.NET Core"}]}
            """;
        var llm = new ScriptedLlm(new LlmResponse(answer));
        var context = Context(selectSkills: true, baseCv: BaseCv);

        await Step(llm).ExecuteAsync(context, CancellationToken.None);

        Assert.True(context.PauseRequested);
        Assert.Equal([new SkillInCv(".NET", "ASP.NET Core")], context.Artifacts.Get(ArtifactKeys.JobKeywords).InCv);
        Assert.Contains(llm.Requests.Single().Attachments, a => a.FileName == PromptBuilder.BaseCvFileName && a.Content.Contains("ASP.NET Core"));
    }

    [Fact]
    public async Task Checked_in_cv_marks_are_saved_without_selection_too()
    {
        const string answer = """
            {"required_skills":[".NET","Kubernetes"],
             "in_cv":[{"term":".NET","evidence":"ASP.NET Core"},{"term":"Kubernetes","evidence":"Kubernetes"}]}
            """;
        var context = Context(selectSkills: false, baseCv: BaseCv);

        await Step(new ScriptedLlm(new LlmResponse(answer))).ExecuteAsync(context, CancellationToken.None);

        Assert.Equal([new SkillInCv(".NET", "ASP.NET Core")], context.Artifacts.Get(ArtifactKeys.JobKeywords).InCv);
    }

    [Fact]
    public async Task Malformed_in_cv_leaves_the_skills_without_marks()
    {
        var context = Context(selectSkills: true, baseCv: BaseCv);
        var answer = KeywordsJson.TrimEnd('}') + ""","in_cv":"oops"}""";

        await Step(new ScriptedLlm(new LlmResponse(answer))).ExecuteAsync(context, CancellationToken.None);

        Assert.True(context.PauseRequested);
        var keywords = context.Artifacts.Get(ArtifactKeys.JobKeywords);
        Assert.Equal(["Go", "Kubernetes"], keywords.RequiredSkills);
        Assert.Null(keywords.InCv);
    }

    [Fact]
    public async Task Answer_without_in_cv_is_parsed_as_before()
    {
        var context = Context(selectSkills: true, baseCv: BaseCv);

        await Step(new ScriptedLlm(new LlmResponse(KeywordsJson))).ExecuteAsync(context, CancellationToken.None);

        var keywords = context.Artifacts.Get(ArtifactKeys.JobKeywords);
        Assert.Equal(["Go", "Kubernetes"], keywords.RequiredSkills);
        Assert.Null(keywords.InCv);
    }

    [Fact]
    public async Task Llm_free_pipeline_skips_extraction_and_the_pause()
    {
        var llm = new ScriptedLlm();
        var progress = new List<StepProgress>();
        var context = Context(selectSkills: true, progress: progress);
        var options = Options.Create(new PipelineOptions { Steps = ["extract-keywords", "copy-base-cv", "compress"] });
        var step = new ExtractKeywordsStep(
            new JobKeywordExtractor(TestPrompts.Builder(), llm), NullLogger<ExtractKeywordsStep>.Instance, options);

        await step.ExecuteAsync(context, CancellationToken.None);

        Assert.Empty(llm.Requests);
        Assert.False(context.PauseRequested);
        Assert.False(context.Artifacts.Contains(ArtifactKeys.JobKeywords));
        Assert.Contains(progress, p => p.Message == ExtractKeywordsStep.NoAdaptationMessage);
    }

    [Fact]
    public void Pipeline_with_extract_keywords_first_is_valid()
    {
        var extractor = new JobKeywordExtractor(TestPrompts.Builder(), new ScriptedLlm());
        IPipelineStep[] steps =
        [
            new ExtractKeywordsStep(extractor, NullLogger<ExtractKeywordsStep>.Instance),
            new CvAdaptationStep(TestPrompts.Builder(), new LlmProviderCatalog([]), new ScriptedLlm(), NullLogger<CvAdaptationStep>.Instance),
            new CompressStep(new CvCompressor(TestPrompts.Builder(), new ScriptedLlm(), TestPrompts.Options(), NullLogger<CvCompressor>.Instance)),
        ];
        var runner = new PipelineRunner(
            steps,
            Options.Create(new PipelineOptions { Steps = ["extract-keywords", "adapt", "compress"], RequiredArtifacts = ["adapted-cv"] }),
            NullLogger<PipelineRunner>.Instance);

        runner.Validate();
    }

    private static ExtractKeywordsStep Step(ILlmClient llm) =>
        new(new JobKeywordExtractor(TestPrompts.Builder(), llm), NullLogger<ExtractKeywordsStep>.Instance);

    private static readonly CvDocument BaseCv = new()
    {
        Skills = [new CvSkill { Name = "Backend", Keywords = ["ASP.NET Core"] }],
        Meta = new CvMeta { AtsKeywords = ["Kubernetes"] },
    };

    private static PipelineContext Context(
        string vacancy = "We need Go", bool selectSkills = false, List<StepProgress>? progress = null, CvDocument? baseCv = null) => new()
    {
        JobId = JobId.New(),
        Request = new AdaptationRequest(vacancy, baseCv ?? new CvDocument(), "fake", null, "model", SelectSkills: selectSkills),
        WorkDir = Directory.CreateTempSubdirectory("extract-step-tests"),
        Progress = new ListProgress(progress ?? []),
    };

    private sealed class ListProgress(List<StepProgress> items) : IProgress<StepProgress>
    {
        public void Report(StepProgress value) => items.Add(value);
    }
}
