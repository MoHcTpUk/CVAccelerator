using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CvAccelerator.Adaptation.Tests;

public sealed class CvCompressorTests
{
    private const int Limit = 100;

    [Fact]
    public async Task Cv_within_the_limit_is_returned_without_llm()
    {
        var llm = new ScriptedLlm();
        var cv = CvOfLength(90);

        var result = await Compressor(llm).CompressAsync(Request(), cv, null, WorkDir(), "job", null, CancellationToken.None);

        Assert.Empty(llm.Requests);
        Assert.Same(cv, result.Cv);
        Assert.True(result.LimitMet);
        Assert.Equal(0, result.Attempts);
        Assert.Null(result.Summary);
    }

    [Fact]
    public async Task Job_without_page_limit_is_not_compressed()
    {
        var llm = new ScriptedLlm();

        var result = await Compressor(llm).CompressAsync(Request(onePage: false), CvOfLength(500), null, WorkDir(), "job", null, CancellationToken.None);

        Assert.Empty(llm.Requests);
        Assert.Null(result.Limit);
        Assert.True(result.LimitMet);
    }

    [Fact]
    public async Task Compressed_on_the_first_attempt()
    {
        var llm = new ScriptedLlm(Answer(95, "- **Навыки** — объединены"));
        var workDir = WorkDir();

        var result = await Compressor(llm).CompressAsync(Request(), CvOfLength(150), null, workDir, "job", null, CancellationToken.None);

        Assert.Single(llm.Requests);
        Assert.Equal(1, result.Attempts);
        Assert.True(result.LimitMet);
        Assert.Equal(95, CvTextLength.Count(result.Cv));
        Assert.Equal(150, result.LengthBefore);
        Assert.Equal(95, result.LengthAfter);
        Assert.Contains("Current length: 150", llm.Requests[0].Prompt);
        Assert.True(File.Exists(Path.Combine(workDir.FullName, "compress", "1", "prompt.md")));
        Assert.True(File.Exists(Path.Combine(workDir.FullName, "compress", "1", "llm-output.json")));
    }

    [Fact]
    public async Task Two_attempts_without_reaching_the_limit_keep_the_last_cv()
    {
        var llm = new ScriptedLlm(Answer(130), Answer(110));

        var result = await Compressor(llm).CompressAsync(Request(), CvOfLength(150), null, WorkDir(), "job", null, CancellationToken.None);

        Assert.Equal(2, llm.Requests.Count);
        Assert.Contains("Current length: 130", llm.Requests[1].Prompt);
        Assert.Equal(2, result.Attempts);
        Assert.False(result.LimitMet);
        Assert.Equal(110, CvTextLength.Count(result.Cv));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Llm_or_parse_error_keeps_the_cv_before_compression(object failure)
    {
        var llm = new ScriptedLlm(failure);
        var cv = CvOfLength(150);

        var result = await Compressor(llm).CompressAsync(Request(), cv, null, WorkDir(), "job", null, CancellationToken.None);

        Assert.Same(cv, result.Cv);
        Assert.False(result.LimitMet);
        Assert.NotNull(result.Error);
        Assert.Contains("Сжатие не удалось", result.Summary);
    }

    public static TheoryData<object> Failures() =>
    [
        new InvalidOperationException("provider down"),
        new LlmResponse("not json"),
        // A timeout inside the client is not the cancellation of the job.
        new OperationCanceledException(),
    ];

    [Fact]
    public async Task Error_on_the_second_attempt_keeps_the_first_result()
    {
        var llm = new ScriptedLlm(Answer(130), new InvalidOperationException("provider down"));

        var result = await Compressor(llm).CompressAsync(Request(), CvOfLength(150), null, WorkDir(), "job", null, CancellationToken.None);

        Assert.Equal(130, CvTextLength.Count(result.Cv));
        Assert.Equal(2, result.Attempts);
    }

    [Fact]
    public async Task Cancellation_is_passed_on()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var llm = new ScriptedLlm(new OperationCanceledException(cts.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Compressor(llm).CompressAsync(Request(), CvOfLength(150), null, WorkDir(), "job", null, cts.Token));
    }

    [Fact]
    public void Report_has_lengths_and_the_model_report()
    {
        var report = CvCompressor.Report(
            new CvCompression(new CvDocument(), null, 4600, 3950, 4000, 1, LimitMet: true),
            ["- **Навыки** — убраны нерелевантные"]);

        Assert.Contains("4600 → 3950", report);
        Assert.Contains("лимит 4000", report);
        Assert.Contains("**Навыки**", report);
        Assert.DoesNotContain("⚠️", report);
    }

    [Fact]
    public void Report_warns_when_the_limit_is_not_met()
    {
        var report = CvCompressor.Report(new CvCompression(new CvDocument(), null, 4600, 4200, 4000, 2, LimitMet: false), []);

        Assert.Contains("4600 → 4200", report);
        Assert.Contains("⚠️ CV длиннее лимита: 4200 / 4000", report);
    }

    private static CvCompressor Compressor(ILlmClient llm) =>
        new(TestPrompts.Builder(Limit), llm, TestPrompts.Options(Limit), NullLogger<CvCompressor>.Instance);

    private static AdaptationRequest Request(bool onePage = true) =>
        new("We need C#", new CvDocument(), "fake", null, "model", OnePage: onePage);

    /// <summary>A CV whose visible text is exactly <paramref name="length"/> characters.</summary>
    internal static CvDocument CvOfLength(int length) =>
        new() { Basics = new CvBasics { Name = "Jane", Summary = new string('x', length - 4) } };

    private static LlmResponse Answer(int length, string? summary = null) =>
        new(CvJson.Serialize(CvOfLength(length)), summary);

    private static DirectoryInfo WorkDir() => Directory.CreateTempSubdirectory("compress-tests");
}
