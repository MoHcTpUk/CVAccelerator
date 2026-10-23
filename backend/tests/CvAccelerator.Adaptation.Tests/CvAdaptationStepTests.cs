using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;

namespace CvAccelerator.Adaptation.Tests;

public sealed class CvAdaptationStepTests : IDisposable
{
    private static readonly string AdaptedJson = CvJson.Serialize(TestData.BaseCv with
    {
        Basics = TestData.BaseCv.Basics! with { Summary = "Senior .NET Engineer with Kafka." },
        Meta = new CvMeta { TargetCompany = "Northwind Health", AtsKeywords = ["Kafka", "Terraform"] },
    });

    private readonly TempDirectory _workDir = new();

    public void Dispose() => _workDir.Dispose();

    [Fact]
    public void Step_DeclaresNameAndArtifacts()
    {
        var step = CreateStep(new FakeLlmClient(_ => AdaptedJson));

        step.Name.ShouldBe("adapt");
        CvAdaptationStep.StepName.ShouldBe("adapt");
        step.Reads.ShouldBeEmpty();
        step.Writes.ShouldBe([ArtifactKeys.AdaptedCv]);
    }

    [Fact]
    public async Task Execute_Success_WritesAdaptedCv()
    {
        var context = TestData.Context(_workDir.Directory);

        await CreateStep(new FakeLlmClient(_ => AdaptedJson)).ExecuteAsync(context, TestContext.Current.CancellationToken);

        var cv = context.Artifacts.Get(ArtifactKeys.AdaptedCv);
        cv.Basics!.Summary.ShouldBe("Senior .NET Engineer with Kafka.");
        cv.Meta!.TargetCompany.ShouldBe("Northwind Health");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n\t ")]
    public async Task Execute_WithoutVacancy_PassesBaseCvWithoutCallingLlm(string vacancy)
    {
        var llm = new FakeLlmClient(_ => AdaptedJson);
        var progress = new RecordingProgress<StepProgress>();
        var context = new PipelineContext
        {
            JobId = JobId.New(),
            Request = TestData.Request() with { VacancyText = vacancy },
            WorkDir = _workDir.Directory,
            Progress = progress,
        };

        await CreateStep(llm).ExecuteAsync(context, TestContext.Current.CancellationToken);

        llm.Requests.ShouldBeEmpty();
        context.Artifacts.Get(ArtifactKeys.AdaptedCv).ShouldBe(TestData.BaseCv);
        progress.Values.ShouldContain(p => p.Message == CvAdaptationStep.NoVacancyMessage);
    }

    [Fact]
    public async Task Execute_SendsExpectedLlmRequest()
    {
        var llm = new FakeLlmClient(_ => AdaptedJson);
        var context = TestData.Context(_workDir.Directory);

        await CreateStep(llm).ExecuteAsync(context, TestContext.Current.CancellationToken);

        var request = llm.Requests.ShouldHaveSingleItem();
        request.AgentId.ShouldBe("claude-code");
        request.ModelId.ShouldBe("claude-sonnet-5-5");
        request.OutputFileName.ShouldBe("adapted-cv.json");
        request.CorrelationId.ShouldBe(context.JobId.ToString());
        request.Timeout.ShouldBeNull();
        request.Prompt.ShouldStartWith("<!-- prompt: adapt-cv v4 -->");
        request.Attachments.Select(a => a.FileName).ShouldBe(["vacancy.txt", "base-cv.json"]);
        request.Attachments[0].Content.ShouldBe(TestData.Vacancy);
        request.Prompt.ShouldNotContain(TestData.Vacancy);
    }

    [Fact]
    public async Task Execute_WritesDebugFiles()
    {
        var context = TestData.Context(_workDir.Directory);

        await CreateStep(new FakeLlmClient(_ => AdaptedJson)).ExecuteAsync(context, TestContext.Current.CancellationToken);

        var dir = Path.Combine(_workDir.Directory.FullName, "adapt");
        File.ReadAllText(Path.Combine(dir, "prompt.md")).ShouldStartWith("<!-- prompt: adapt-cv v4 -->");
        File.ReadAllText(Path.Combine(dir, "vacancy.txt")).ShouldBe(TestData.Vacancy);
        File.ReadAllText(Path.Combine(dir, "base-cv.json")).ShouldBe(CvJson.Serialize(TestData.BaseCv));
        File.ReadAllText(Path.Combine(dir, "llm-output.json")).ShouldBe(AdaptedJson);
    }

    [Fact]
    public async Task Execute_ReportsProgressAndForwardsClientMessages()
    {
        var progress = new RecordingProgress<StepProgress>();
        var context = TestData.Context(_workDir.Directory, progress);
        var llm = new FakeLlmClient(request =>
        {
            request.Progress!.Report("Агент запущен");
            return AdaptedJson;
        });

        await CreateStep(llm).ExecuteAsync(context, TestContext.Current.CancellationToken);

        progress.Values.ShouldBe(
        [
            new StepProgress("adapt", StepState.Running, "Агент Claude Code (claude-sonnet-5-5) адаптирует CV…"),
            new StepProgress("adapt", StepState.Running, "Агент запущен"),
        ]);
    }

    [Fact]
    public async Task Execute_AgentSummary_ReportedAsStepSummary()
    {
        var progress = new RecordingProgress<StepProgress>();
        var context = TestData.Context(_workDir.Directory, progress);
        var llm = new FakeLlmClient(_ => AdaptedJson, summary: "1. **Summary rewritten**");

        await CreateStep(llm).ExecuteAsync(context, TestContext.Current.CancellationToken);

        llm.Requests.ShouldHaveSingleItem().SummaryFileName.ShouldBe("summary.md");
        progress.Values[^1].ShouldBe(new StepProgress("adapt", StepState.Running, Summary: "1. **Summary rewritten**"));
    }

    [Theory]
    [InlineData("```json\n{0}\n```")]
    [InlineData("```\n{0}\n```")]
    [InlineData("﻿  \n{0}\n\n")]
    [InlineData("  ```json\r\n{0}\r\n```  \n")]
    public async Task Execute_AcceptsFencedOrPaddedAnswer(string format)
    {
        var context = TestData.Context(_workDir.Directory);
        var answer = format.Replace("{0}", AdaptedJson, StringComparison.Ordinal);

        await CreateStep(new FakeLlmClient(_ => answer)).ExecuteAsync(context, TestContext.Current.CancellationToken);

        context.Artifacts.Get(ArtifactKeys.AdaptedCv).Meta!.TargetCompany.ShouldBe("Northwind Health");
    }

    [Fact]
    public async Task Execute_InvalidJson_ThrowsAdaptationExceptionWithParseError()
    {
        var answer = "{ \"basics\": { \"name\": \"Alex\" ";
        var context = TestData.Context(_workDir.Directory);

        var ex = await Should.ThrowAsync<AdaptationException>(() =>
            CreateStep(new FakeLlmClient(_ => answer)).ExecuteAsync(context, TestContext.Current.CancellationToken));

        ex.Step.ShouldBe("adapt");
        ex.Message.ShouldStartWith("Ответ модели не является корректным CV в формате JSON Resume: Некорректный CV JSON:");
        ex.Details.ShouldBe(answer);
        ex.InnerException.ShouldBeOfType<CvJsonException>();
        context.Artifacts.Contains(ArtifactKeys.AdaptedCv).ShouldBeFalse();
        File.ReadAllText(Path.Combine(_workDir.Directory.FullName, "adapt", "llm-output.json")).ShouldBe(answer);
    }

    [Fact]
    public async Task Execute_NonObjectJson_ThrowsAdaptationException()
    {
        var ex = await Should.ThrowAsync<AdaptationException>(() =>
            CreateStep(new FakeLlmClient(_ => "[1, 2]"))
                .ExecuteAsync(TestData.Context(_workDir.Directory), TestContext.Current.CancellationToken));

        ex.Message.ShouldContain("должен быть объектом");
    }

    [Fact]
    public async Task Execute_LongInvalidAnswer_TruncatesDetails()
    {
        var answer = "not json " + new string('x', 10_000);

        var ex = await Should.ThrowAsync<AdaptationException>(() =>
            CreateStep(new FakeLlmClient(_ => answer))
                .ExecuteAsync(TestData.Context(_workDir.Directory), TestContext.Current.CancellationToken));

        ex.Details!.Length.ShouldBe(4000);
        ex.Details.ShouldBe(answer[..4000]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n\t ")]
    [InlineData("﻿")]
    [InlineData("```json\n```")]
    public async Task Execute_EmptyAnswer_Throws(string answer)
    {
        var ex = await Should.ThrowAsync<AdaptationException>(() =>
            CreateStep(new FakeLlmClient(_ => answer))
                .ExecuteAsync(TestData.Context(_workDir.Directory), TestContext.Current.CancellationToken));

        ex.Message.ShouldBe("Модель вернула пустой ответ");
    }

    [Fact]
    public async Task Execute_ClientException_IsNotWrapped()
    {
        var error = new TestPipelineException();
        var llm = new FakeLlmClient(_ => throw error);

        var ex = await Should.ThrowAsync<TestPipelineException>(() =>
            CreateStep(llm).ExecuteAsync(TestData.Context(_workDir.Directory), TestContext.Current.CancellationToken));

        ex.ShouldBeSameAs(error);
        llm.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Execute_UnknownAgent_UsesAgentIdInProgress()
    {
        var progress = new RecordingProgress<StepProgress>();
        var context = TestData.Context(_workDir.Directory, progress);
        context = new PipelineContext
        {
            JobId = context.JobId,
            Request = TestData.Request("other-agent", "m1"),
            WorkDir = context.WorkDir,
            Progress = progress,
        };

        await CreateStep(new FakeLlmClient(_ => AdaptedJson)).ExecuteAsync(context, TestContext.Current.CancellationToken);

        progress.Values[0].Message.ShouldBe("Агент other-agent (m1) адаптирует CV…");
    }

    private static CvAdaptationStep CreateStep(ILlmClient llm) =>
        new(new PromptBuilder(new PromptLibrary(new InMemoryPromptStore())), TestData.Catalog(), llm,
            NullLogger<CvAdaptationStep>.Instance);

    private sealed class TestPipelineException() : PipelineException("adapt", "Orca failed");
}
