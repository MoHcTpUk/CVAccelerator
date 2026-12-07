using System.Text;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Adaptation;

/// <summary>
/// Adapts the base CV to the vacancy with an LLM agent. The answer is parsed once, without retries.
/// Without a vacancy text the base CV goes to the next steps unchanged and the LLM is not called. The vacancy terms and
/// the user's skill choice come from the "extract-keywords" step when it ran; with a choice, the CV is checked against it
/// (<see cref="SkillSelectionGuard"/>).
/// </summary>
public sealed partial class CvAdaptationStep(
    PromptBuilder promptBuilder,
    LlmProviderCatalog providerCatalog,
    ILlmClient llmClient,
    ILogger<CvAdaptationStep> logger) : IPipelineStep
{
    public const string StepName = "adapt";

    /// <summary>Debug directory inside the job working directory: prompt, inputs and the raw answer.</summary>
    public const string DirectoryName = "adapt";

    public const string PromptFileName = "prompt.md";
    public const string RawOutputFileName = "llm-output.json";

    /// <summary>How much of an unparsable answer goes to <see cref="PipelineException.Details"/>.</summary>
    public const int MaxDetailsLength = 4000;

    public const string NoVacancyMessage = "Вакансия не указана: CV без адаптации";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.AdaptedCv, ArtifactKeys.SkillViolations];

    public async Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;
        if (string.IsNullOrWhiteSpace(request.VacancyText))
        {
            LogNoVacancy();
            context.Artifacts.Set(ArtifactKeys.AdaptedCv, request.BaseCv);
            context.Progress.Report(new StepProgress(StepName, StepState.Running, NoVacancyMessage));
            return;
        }

        context.Artifacts.TryGet(ArtifactKeys.JobKeywords, out var keywords);
        context.Artifacts.TryGet(ArtifactKeys.SkillSelection, out var selection);
        var prompt = await promptBuilder.BuildAsync(request, keywords, selection, cancellationToken).ConfigureAwait(false);
        LogPromptBuilt(prompt.Version, request.ProviderId, request.AgentId ?? "-", request.ModelId);

        var directory = Directory.CreateDirectory(Path.Combine(context.WorkDir.FullName, DirectoryName));
        await WriteAsync(directory, PromptFileName, prompt.Text, cancellationToken).ConfigureAwait(false);
        foreach (var attachment in prompt.Attachments)
            await WriteAsync(directory, attachment.FileName, attachment.Content, cancellationToken).ConfigureAwait(false);

        var displayName = providerCatalog.Describe(request.ProviderId, request.AgentId);
        context.Progress.Report(new StepProgress(
            StepName, StepState.Running, $"{displayName} ({request.ModelId}) адаптирует CV…"));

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
                CorrelationId = context.JobId.ToString(),
                Progress = new StepMessageProgress(context.Progress),
            },
            cancellationToken).ConfigureAwait(false);
        var answer = response.Content;

        await WriteAsync(directory, RawOutputFileName, answer, cancellationToken).ConfigureAwait(false);

        var cv = KeepMeta(Parse(answer), request.BaseCv);
        LogAdapted(answer.Length, cv.Work?.Count ?? 0);
        var report = selection is null ? null : CheckSkills(context, ref cv, selection);
        context.Artifacts.Set(ArtifactKeys.AdaptedCv, cv);

        var summary = JoinReports(response.Summary, report);
        if (summary is not null)
            context.Progress.Report(new StepProgress(StepName, StepState.Running, Summary: summary));
    }

    /// <summary>Strips a BOM, surrounding whitespace and one enclosing Markdown fence, then parses the CV.</summary>
    internal static CvDocument Parse(string answer)
    {
        var json = StripFence(answer.Trim().TrimStart('﻿').Trim());
        if (json.Length == 0)
            throw new AdaptationException("Модель вернула пустой ответ");

        try
        {
            return CvJson.Parse(json);
        }
        catch (CvJsonException ex)
        {
            throw new AdaptationException(
                $"Ответ модели не является корректным CV в формате JSON Resume: {ex.Message}",
                answer.Length > MaxDetailsLength ? answer[..MaxDetailsLength] : answer,
                ex);
        }
    }

    /// <summary>
    /// The LLM must not write <c>meta</c>: the answer gets the <c>meta</c> of the CV it was given (none if that CV has
    /// none), whatever the model wrote there.
    /// </summary>
    public static CvDocument KeepMeta(CvDocument answer, CvDocument input)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(input);
        return answer with { Meta = input.Meta };
    }

    /// <summary>Removes one enclosing Markdown fence, if the text has it.</summary>
    public static string StripFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal))
            return text;

        // Opening fence: ``` or ```json (any info string) up to the end of the line.
        var firstLineEnd = text.IndexOf('\n', StringComparison.Ordinal);
        if (firstLineEnd < 0)
            return text;

        var body = text[(firstLineEnd + 1)..].TrimEnd();
        if (body.EndsWith("```", StringComparison.Ordinal))
            body = body[..^3];

        return body.Trim();
    }

    /// <summary>
    /// Applies <see cref="SkillSelectionGuard"/> to <paramref name="cv"/> and stores its violations; returns the line
    /// for the step's report.
    /// </summary>
    internal static string? CheckSkills(PipelineContext context, ref CvDocument cv, SkillSelection selection)
    {
        var result = SkillSelectionGuard.Apply(cv, selection);
        cv = result.Cv;
        context.Artifacts.Set(ArtifactKeys.SkillViolations, result.Violations);
        return result.Report;
    }

    /// <summary>The agent's summary followed by the check's report; <c>null</c> when both are missing.</summary>
    internal static string? JoinReports(string? summary, string? report) =>
        (summary, report) switch
        {
            (null, null) => null,
            (_, null) => summary,
            (null, _) => report,
            _ => $"{summary.TrimEnd()}\n\n{report}",
        };

    private static Task WriteAsync(DirectoryInfo directory, string fileName, string content, CancellationToken ct) =>
        File.WriteAllTextAsync(Path.Combine(directory.FullName, fileName), content, Utf8NoBom, ct);

    /// <summary>Forwards LLM client statuses as <see cref="StepState.Running"/> progress of this step.</summary>
    private sealed class StepMessageProgress(IProgress<StepProgress> progress) : IProgress<string>
    {
        public void Report(string value) => progress.Report(new StepProgress(StepName, StepState.Running, value));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Prompt {PromptVersion} built for provider {ProviderId}, agent {AgentId}, model {ModelId}")]
    private partial void LogPromptBuilt(string promptVersion, string providerId, string agentId, string modelId);

    [LoggerMessage(Level = LogLevel.Information, Message = "No vacancy text: the base CV is used without adaptation")]
    private partial void LogNoVacancy();

    [LoggerMessage(Level = LogLevel.Information, Message = "Adapted CV parsed: {AnswerChars} chars, {WorkCount} work item(s)")]
    private partial void LogAdapted(int answerChars, int workCount);
}
