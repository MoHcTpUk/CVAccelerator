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
            Request(onePage: true), CvCompressorTests.CvOfLength(90), "add a point", keywords,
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
            Request(onePage: true), CvCompressorTests.CvOfLength(90), "shorter", null,
            Directory.CreateTempSubdirectory("refine-tests"), "job", null, CancellationToken.None);

        Assert.Single(llm.Requests);
        Assert.Equal("1. **Опыт** — сокращён", result.Summary);
    }

    [Fact]
    public async Task Job_without_page_limit_is_not_compressed_after_refinement()
    {
        var llm = new ScriptedLlm(new LlmResponse(CvJson.Serialize(CvCompressorTests.CvOfLength(500))));

        var result = await Service(llm).RefineAsync(
            Request(onePage: false), CvCompressorTests.CvOfLength(90), "longer", null,
            Directory.CreateTempSubdirectory("refine-tests"), "job", null, CancellationToken.None);

        Assert.Single(llm.Requests);
        Assert.Equal(500, CvTextLength.Count(result.Cv));
        Assert.Null(result.Summary);
    }

    private static CvRefinementService Service(ILlmClient llm) => new(
        TestPrompts.Builder(Limit),
        llm,
        new CvCompressor(TestPrompts.Builder(Limit), llm, TestPrompts.Options(Limit), NullLogger<CvCompressor>.Instance));

    private static AdaptationRequest Request(bool onePage) =>
        new("We need C#", new CvDocument(), "fake", null, "model", OnePage: onePage);
}
