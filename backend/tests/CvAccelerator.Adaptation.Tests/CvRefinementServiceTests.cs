using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CvAccelerator.Adaptation.Tests;

public sealed class CvRefinementServiceTests
{
    private const int Limit = 100;

    [Fact]
    public async Task Refined_cv_longer_than_the_limit_is_compressed_with_a_joined_report()
    {
        var llm = new ScriptedLlm(
            new LlmResponse(CvJson.Serialize(CvCompressorTests.CvOfLength(130)), "1. **Опыт** — добавлен пункт"),
            new LlmResponse(CvJson.Serialize(CvCompressorTests.CvOfLength(98)), "- **Навыки** — объединены"));
        var keywords = new JobKeywords { RequiredSkills = ["Kubernetes"] };

        var result = await Service(llm).RefineAsync(
            Request(onePage: true), CvCompressorTests.CvOfLength(90), "add a point", keywords, null,
            Directory.CreateTempSubdirectory("refine-tests"), "job", null, CancellationToken.None);

        Assert.Equal(2, llm.Requests.Count);
        Assert.Equal("refined-cv.json", llm.Requests[0].OutputFileName);
        Assert.Equal("compressed-cv.json", llm.Requests[1].OutputFileName);
        Assert.Contains("\"Kubernetes\"", llm.Requests[1].Prompt);
        Assert.Equal(98, CvTextLength.Count(result.Cv));
        Assert.StartsWith("1. **Опыт** — добавлен пункт\n\nДлина CV: 130 → 98", result.Summary);
        Assert.EndsWith("- **Навыки** — объединены", result.Summary);
    }

    [Fact]
    public async Task Refined_cv_within_the_limit_keeps_the_refinement_report_only()
    {
        var llm = new ScriptedLlm(new LlmResponse(CvJson.Serialize(CvCompressorTests.CvOfLength(95)), "1. **Опыт** — сокращён"));

        var result = await Service(llm).RefineAsync(
            Request(onePage: true), CvCompressorTests.CvOfLength(90), "shorter", null, null,
            Directory.CreateTempSubdirectory("refine-tests"), "job", null, CancellationToken.None);

        Assert.Single(llm.Requests);
        Assert.Equal("1. **Опыт** — сокращён", result.Summary);
    }

    [Fact]
    public async Task Unselected_skill_in_a_refined_highlight_is_reported_as_a_violation()
    {
        var refined = new CvDocument
        {
            Basics = new CvBasics { Name = "Jane" },
            Work = [new CvWork { Name = "Acme", Position = "Dev", Highlights = ["Built APIs", "Ran Kubernetes clusters"] }],
            Skills = [new CvSkill { Name = "Cloud", Keywords = ["Kubernetes", "AWS"] }],
        };
        var llm = new ScriptedLlm(new LlmResponse(CvJson.Serialize(refined), "1. **Опыт** — добавлен пункт"));
        var selection = new SkillSelection(["Terraform"], ["Kubernetes"], UnselectedAllowed: false);

        var result = await Service(llm).RefineAsync(
            Request(onePage: false), refined, "add a point", null, selection,
            Directory.CreateTempSubdirectory("refine-tests"), "job", null, CancellationToken.None);

        Assert.Equal(["AWS", "Terraform"], result.Cv.Skills![0].Keywords);
        Assert.Equal([new SkillViolation("Kubernetes", "work[0].highlights[1]")], result.SkillViolations);
        Assert.Contains("Kubernetes (work[0].highlights[1])", result.Summary, StringComparison.Ordinal);
        Assert.Contains("\"forbidden\"", llm.Requests[0].Prompt);
    }

    [Fact]
    public async Task Job_without_page_limit_is_not_compressed_after_refinement()
    {
        var llm = new ScriptedLlm(new LlmResponse(CvJson.Serialize(CvCompressorTests.CvOfLength(500))));

        var result = await Service(llm).RefineAsync(
            Request(onePage: false), CvCompressorTests.CvOfLength(90), "longer", null, null,
            Directory.CreateTempSubdirectory("refine-tests"), "job", null, CancellationToken.None);

        Assert.Single(llm.Requests);
        Assert.Equal(500, CvTextLength.Count(result.Cv));
        Assert.Null(result.Summary);
    }

    [Fact]
    public async Task Meta_written_by_the_model_is_replaced_with_the_meta_of_the_current_cv()
    {
        var current = CvCompressorTests.CvOfLength(90) with { Meta = new CvMeta { Version = "1.0" } };
        var refined = CvCompressorTests.CvOfLength(95) with
        {
            Meta = new CvMeta { TargetCompany = "Acme", AtsKeywords = ["Kubernetes"] },
        };
        var llm = new ScriptedLlm(new LlmResponse(CvJson.Serialize(refined)));

        var result = await Service(llm).RefineAsync(
            Request(onePage: false), current, "shorter", null, null,
            Directory.CreateTempSubdirectory("refine-tests"), "job", null, CancellationToken.None);

        Assert.Equal(current.Meta, result.Cv.Meta);
    }

    [Fact]
    public void KeepMeta_drops_meta_when_the_input_cv_has_none()
    {
        var answer = new CvDocument { Meta = new CvMeta { TargetCompany = "Acme" } };

        Assert.Null(CvAdaptationStep.KeepMeta(answer, new CvDocument()).Meta);
    }

    private static CvRefinementService Service(ILlmClient llm) => new(
        TestPrompts.Builder(Limit),
        llm,
        new CvCompressor(TestPrompts.Builder(Limit), llm, TestPrompts.Options(Limit), NullLogger<CvCompressor>.Instance));

    private static AdaptationRequest Request(bool onePage) =>
        new("We need C#", new CvDocument(), "fake", null, "model", OnePage: onePage);
}
