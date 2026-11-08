using System.Text.Json;
using System.Text.Json.Nodes;
using CvAccelerator.Adaptation;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;
using CvAccelerator.Core.Scoring;
using CvAccelerator.Core.UserTexts;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CvAccelerator.Scoring.Tests;

public sealed class AtsScoreTests
{
    private const string KeywordsJson = """{"role":"Dev","required_skills":["C#"],"preferred_skills":[],"keywords":["Docker"]}""";

    private static string GoldenPath(string file) => Path.Combine(AppContext.BaseDirectory, "Golden", file);

    public static TheoryData<string> CaseNames()
    {
        var data = new TheoryData<string>();
        foreach (var node in JsonNode.Parse(File.ReadAllText(GoldenPath("cases.json")))!.AsArray())
            data.Add((string)node!["name"]!);
        return data;
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Port_matches_resume_matcher(string name)
    {
        var testCase = JsonNode.Parse(File.ReadAllText(GoldenPath("cases.json")))!.AsArray()
            .First(n => (string)n!["name"]! == name)!;
        var expected = JsonNode.Parse(File.ReadAllText(GoldenPath("expected.json")))![name]!;
        var keywords = testCase["keywords"].Deserialize<JobKeywords>()!;

        var actual = ResumeMatcherScorer.Score(ToResume(testCase["resume"]!), keywords, ToResume(testCase["master"]!));

        var sub = expected["sub_scores"]!;
        Assert.Equal((double)expected["overall_score"]!, actual.Overall, 1);
        Assert.Equal((double)sub["keyword_match"]!, actual.SubScores.KeywordMatch, 1);
        Assert.Equal((double)sub["skills_coverage"]!, actual.SubScores.SkillsCoverage, 1);
        Assert.Equal((double?)sub["title_match"], actual.SubScores.TitleMatch);
        Assert.Equal((double)sub["section_completeness"]!, actual.SubScores.SectionCompleteness, 1);
        Assert.Equal((double?)sub["date_consistency"], actual.SubScores.DateConsistency);
        Assert.Equal(Strings(expected["missing_keywords"]), actual.MissingKeywords);
        Assert.Equal(Strings(expected["injectable_keywords"]), actual.InjectableKeywords);
    }

    [Fact]
    public void Meta_keywords_do_not_count()
    {
        var cv = new CvDocument { Meta = new CvMeta { AtsKeywords = ["Kubernetes"], TargetPosition = "Kubernetes" } };
        var keywords = new JobKeywords { Keywords = ["Kubernetes"] };

        Assert.Equal(0, ResumeMatcherScorer.CalculateKeywordMatch(ScoringResume.From(cv), keywords));
    }

    [Fact]
    public async Task Step_writes_scores_of_base_and_final_cv()
    {
        var context = Context(BaseCv(), FinalCv());

        await Step(new FakeLlm(KeywordsJson)).ExecuteAsync(context, CancellationToken.None);

        var score = context.Artifacts.Get(ArtifactKeys.AtsScore);
        Assert.True(score.Overall > score.BaseOverall);
        Assert.Equal(100, score.SubScores.KeywordMatch);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"role":"Dev","required_skills":[]}""")]
    public async Task Bad_answer_leaves_job_without_score(string answer)
    {
        var context = Context(BaseCv(), FinalCv());

        await Step(new FakeLlm(answer)).ExecuteAsync(context, CancellationToken.None);

        Assert.False(context.Artifacts.TryGet(ArtifactKeys.AtsScore, out _));
    }

    [Fact]
    public async Task Llm_error_leaves_job_without_score()
    {
        var context = Context(BaseCv(), FinalCv());

        await Step(new FakeLlm(new InvalidOperationException("no provider"))).ExecuteAsync(context, CancellationToken.None);

        Assert.False(context.Artifacts.TryGet(ArtifactKeys.AtsScore, out _));
    }

    [Fact]
    public async Task Timeout_inside_llm_client_is_not_cancellation_of_the_job()
    {
        var context = Context(BaseCv(), FinalCv());

        await Step(new FakeLlm(new OperationCanceledException())).ExecuteAsync(context, CancellationToken.None);

        Assert.False(context.Artifacts.TryGet(ArtifactKeys.AtsScore, out _));
    }

    [Fact]
    public async Task Cancellation_is_passed_on()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Step(new FakeLlm(new OperationCanceledException(cts.Token))).ExecuteAsync(Context(BaseCv(), FinalCv()), cts.Token));
    }

    [Fact]
    public void Runner_accepts_step_after_the_review_checkpoint()
    {
        IPipelineStep[] steps =
        [
            new Stub("adapt", [], [ArtifactKeys.AdaptedCv]),
            new StubCheckpoint("review", [ArtifactKeys.AdaptedCv], [ArtifactKeys.AdaptedCv]),
            Step(new FakeLlm(KeywordsJson)),
            new Stub("render-latex", [ArtifactKeys.AdaptedCv], [ArtifactKeys.Latex]),
            new Stub("export-pdf", [ArtifactKeys.AdaptedCv, ArtifactKeys.Latex], [ArtifactKeys.Pdf]),
        ];
        var options = new PipelineOptions { Steps = [.. steps.Select(s => s.Name)], RequiredArtifacts = ["pdf"] };

        new PipelineRunner(steps, Options.Create(options), NullLogger<PipelineRunner>.Instance).Validate();
    }

    private static AtsScoreStep Step(ILlmClient llm) =>
        new(new JobKeywordExtractor(new PromptBuilder(new PromptLibrary(new EmptyTexts())), llm), NullLogger<AtsScoreStep>.Instance);

    private static CvDocument BaseCv() => new() { Basics = new CvBasics { Summary = "Developer" } };

    private static CvDocument FinalCv() => new() { Basics = new CvBasics { Summary = "Developer with C# and Docker" } };

    private static PipelineContext Context(CvDocument baseCv, CvDocument finalCv)
    {
        var context = new PipelineContext
        {
            JobId = JobId.New(),
            Request = new AdaptationRequest("We need C# and Docker", baseCv, "fake", null, "model"),
            WorkDir = Directory.CreateTempSubdirectory("ats-score-tests"),
        };
        context.Artifacts.Set(ArtifactKeys.AdaptedCv, finalCv);
        return context;
    }

    private static string[] Strings(JsonNode? node) => [.. node!.AsArray().Select(n => (string)n!)];

    private static ScoringResume ToResume(JsonNode node)
    {
        var personal = node["personalInfo"];
        var additional = node["additional"];
        return new ScoringResume
        {
            Name = Text(personal?["name"]),
            Title = Text(personal?["title"]),
            Email = Text(personal?["email"]),
            Phone = Text(personal?["phone"]),
            Location = Text(personal?["location"]),
            Summary = Text(node["summary"]),
            WorkExperience = [.. Items(node["workExperience"]).Select(w => new ScoringExperience(
                Text(w["title"]), Text(w["company"]), Text(w["location"]), Text(w["years"]), List(w["description"])))],
            Education = [.. Items(node["education"]).Select(e => new ScoringEducation(
                Text(e["institution"]), Text(e["degree"]), Text(e["years"]), (string?)e["description"]))],
            Projects = [.. Items(node["personalProjects"]).Select(p => new ScoringProject(
                Text(p["name"]), Text(p["role"]), Text(p["years"]), List(p["description"])))],
            TechnicalSkills = List(additional?["technicalSkills"]),
            Languages = List(additional?["languages"]),
            Certifications = List(additional?["certificationsTraining"]),
            Awards = List(additional?["awards"]),
        };
    }

    private static string Text(JsonNode? node) => (string?)node ?? "";

    private static IEnumerable<JsonNode> Items(JsonNode? node) => node?.AsArray().Select(n => n!) ?? [];

    private static string[] List(JsonNode? node) => [.. Items(node).Select(n => (string)n!)];

    private sealed class FakeLlm : ILlmClient
    {
        private readonly string? _answer;
        private readonly Exception? _error;

        public FakeLlm(string answer) => _answer = answer;

        public FakeLlm(Exception error) => _error = error;

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct) =>
            _error is null ? Task.FromResult(new LlmResponse(_answer!)) : Task.FromException<LlmResponse>(_error);
    }

    private sealed class EmptyTexts : IUserTextStore
    {
        public Task<string?> GetAsync(string key, CancellationToken ct = default) => Task.FromResult<string?>(null);

        public Task SaveAsync(string key, string text, CancellationToken ct = default) => Task.CompletedTask;

        public Task<bool> DeleteAsync(string key, CancellationToken ct = default) => Task.FromResult(false);
    }

    private class Stub(string name, ArtifactKey[] reads, ArtifactKey[] writes) : IPipelineStep
    {
        public string Name => name;

        public IReadOnlyCollection<ArtifactKey> Reads => reads;

        public IReadOnlyCollection<ArtifactKey> Writes => writes;

        public Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubCheckpoint(string name, ArtifactKey[] reads, ArtifactKey[] writes)
        : Stub(name, reads, writes), IPipelineCheckpoint;
}
