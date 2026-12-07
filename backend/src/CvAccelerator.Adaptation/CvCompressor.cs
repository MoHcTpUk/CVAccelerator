using System.Text;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Adaptation;

/// <summary>Result of <see cref="CvCompressor.CompressAsync"/>.</summary>
/// <param name="Cv">The compressed CV; the input CV when nothing was compressed.</param>
/// <param name="Summary">Report for the user (Markdown, Russian); <c>null</c> when the LLM was not called.</param>
/// <param name="Limit">Limit of visible characters; <c>null</c> when the job has no page limit.</param>
/// <param name="Attempts">
/// LLM calls made, failed ones included; 0 — the CV fit the limit, the job has no limit or compression is off
/// (<see cref="AdaptationRequest.Compress"/>).
/// </param>
/// <param name="LimitMet">The CV fits the limit (always <c>true</c> without one).</param>
/// <param name="Error">Why the last attempt failed; <c>null</c> when none failed.</param>
public sealed record CvCompression(
    CvDocument Cv,
    string? Summary,
    int LengthBefore,
    int LengthAfter,
    int? Limit,
    int Attempts,
    bool LimitMet,
    string? Error = null);

/// <summary>
/// Shortens a one-page CV that is longer than <see cref="CompressOptions.MaxChars"/> visible characters with the
/// "compress-cv" prompt, at most <see cref="CompressOptions.MaxAttempts"/> LLM calls. Never fails the job: an LLM or
/// parsing error (anything but cancellation) leaves the last valid CV, with a warning in the report. Used by the
/// "compress" step after the adaptation and by <see cref="CvRefinementService"/> after a refinement.
/// </summary>
public sealed partial class CvCompressor(
    PromptBuilder promptBuilder,
    ILlmClient llmClient,
    IOptions<CompressOptions> options,
    ILogger<CvCompressor> logger)
{
    /// <summary>Debug directory inside the job working directory, one subdirectory per attempt.</summary>
    public const string DirectoryName = "compress";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public int MaxChars => options.Value.MaxChars;

    /// <param name="keywords">The vacancy terms the CV was adapted to: the required skills must stay; <c>null</c> when unknown.</param>
    /// <param name="workDir">Job working directory: the debug files go to <see cref="DirectoryName"/> there.</param>
    /// <param name="correlationId">Job id: used in logs and the provider's folder names.</param>
    /// <param name="progress">Intermediate statuses for the UI (Russian).</param>
    public Task<CvCompression> CompressAsync(
        AdaptationRequest request,
        CvDocument cv,
        JobKeywords? keywords,
        DirectoryInfo workDir,
        string correlationId,
        IProgress<string>? progress,
        CancellationToken ct) =>
        CompressAsync(request, cv, keywords, null, workDir, correlationId, progress, ct);

    /// <param name="selection">
    /// The user's choice of vacancy skills: with it, the selected terms must stay instead of the required skills, and
    /// forbidden unselected terms must not come back.
    /// </param>
    public async Task<CvCompression> CompressAsync(
        AdaptationRequest request,
        CvDocument cv,
        JobKeywords? keywords,
        SkillSelection? selection,
        DirectoryInfo workDir,
        string correlationId,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(cv);
        ArgumentNullException.ThrowIfNull(workDir);

        var before = CvTextLength.Count(cv);
        if (!request.OnePage)
            return new CvCompression(cv, null, before, before, null, 0, LimitMet: true);

        var limit = options.Value.MaxChars;
        if (!request.Compress || before <= limit)
            return new CvCompression(cv, null, before, before, limit, 0, LimitMet: before <= limit);

        var maxAttempts = options.Value.MaxAttempts;
        var length = before;
        var attempts = 0;
        string? error = null;
        var reports = new List<string>();

        while (attempts < maxAttempts && length > limit)
        {
            attempts++;
            progress?.Report($"Сжимаю CV: {length} → не больше {limit} символов (попытка {attempts} из {maxAttempts})…");
            try
            {
                var (compressed, report) = await CallAsync(request, cv, keywords, selection, length, limit, workDir, attempts, correlationId, progress, ct)
                    .ConfigureAwait(false);
                cv = compressed;
                length = CvTextLength.Count(cv);
                error = null;
                if (!string.IsNullOrWhiteSpace(report))
                    reports.Add(report.Trim());
                LogAttempt(attempts, length, limit);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                error = ex.Message;
                LogAttemptFailed(attempts, ex);
                break;
            }
        }

        var result = new CvCompression(cv, null, before, length, limit, attempts, length <= limit, error);
        return result with { Summary = Report(result, reports) };
    }

    /// <summary>
    /// The report for the user: lengths before and after, the model's reports, a warning when the CV is still too long
    /// or an attempt failed.
    /// </summary>
    public static string Report(CvCompression compression, IReadOnlyList<string> modelReports)
    {
        var text = new StringBuilder();
        text.Append(CultureInvariant($"Длина CV: {compression.LengthBefore} → {compression.LengthAfter} символов (лимит {compression.Limit})."));
        if (compression.Error is { } error)
            text.Append("\n\n").Append("**Сжатие не удалось:** ").Append(error);
        if (!compression.LimitMet)
            text.Append("\n\n").Append(LimitExceededWarning(compression.LengthAfter, compression.Limit ?? 0));
        foreach (var report in modelReports)
            text.Append("\n\n").Append(report);

        return text.ToString();
    }

    public static string LimitExceededWarning(int length, int limit) =>
        CultureInvariant($"⚠️ CV длиннее лимита: {length} / {limit} символов. На одну страницу его уместит только уплотнение вёрстки; сократите текст вручную, если PDF не соберётся.");

    private async Task<(CvDocument Cv, string? Summary)> CallAsync(
        AdaptationRequest request,
        CvDocument cv,
        JobKeywords? keywords,
        SkillSelection? selection,
        int length,
        int limit,
        DirectoryInfo workDir,
        int attempt,
        string correlationId,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        var prompt = await promptBuilder.BuildCompressAsync(request.VacancyText, cv, keywords, selection, length, limit, ct).ConfigureAwait(false);
        LogPromptBuilt(prompt.Version, attempt, length, limit);

        var directory = Directory.CreateDirectory(Path.Combine(workDir.FullName, DirectoryName, attempt.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        await WriteAsync(directory, CvAdaptationStep.PromptFileName, prompt.Text, ct).ConfigureAwait(false);
        foreach (var attachment in prompt.Attachments)
            await WriteAsync(directory, attachment.FileName, attachment.Content, ct).ConfigureAwait(false);

        var response = await llmClient.CompleteAsync(
            new LlmRequest
            {
                Prompt = prompt.Text,
                Attachments = prompt.Attachments,
                OutputFileName = prompt.OutputFileName,
                SummaryFileName = prompt.SummaryFileName,
                ProviderId = request.ProviderId,
                AgentId = request.AgentId,
                ModelId = request.ModelId,
                CorrelationId = correlationId,
                Progress = progress,
            },
            ct).ConfigureAwait(false);

        await WriteAsync(directory, CvAdaptationStep.RawOutputFileName, response.Content, ct).ConfigureAwait(false);
        return (CvAdaptationStep.KeepMeta(CvAdaptationStep.Parse(response.Content), cv), response.Summary);
    }

    private static string CultureInvariant(FormattableString text) => FormattableString.Invariant(text);

    private static Task WriteAsync(DirectoryInfo directory, string fileName, string content, CancellationToken ct) =>
        File.WriteAllTextAsync(Path.Combine(directory.FullName, fileName), content, Utf8NoBom, ct);

    [LoggerMessage(Level = LogLevel.Information, Message = "Prompt {PromptVersion} built, compression attempt {Attempt}: {Length} chars, limit {Limit}")]
    private partial void LogPromptBuilt(string promptVersion, int attempt, int length, int limit);

    [LoggerMessage(Level = LogLevel.Information, Message = "CV compressed, attempt {Attempt}: {Length} chars, limit {Limit}")]
    private partial void LogAttempt(int attempt, int length, int limit);

    [LoggerMessage(Level = LogLevel.Warning, Message = "CV compression attempt {Attempt} failed; the last valid CV is kept")]
    private partial void LogAttemptFailed(int attempt, Exception exception);
}
