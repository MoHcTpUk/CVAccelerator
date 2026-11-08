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
/// Without a vacancy text the base CV goes to the next steps unchanged and the LLM is not called.
/// </summary>
public sealed partial class CvAdaptationStep(
    PromptBuilder promptBuilder,
    JobKeywordExtractor keywordExtractor,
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

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.JobKeywords, ArtifactKeys.AdaptedCv];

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

        var keywords = await TryExtractKeywordsAsync(context, cancellationToken).ConfigureAwait(false);
        var prompt = await promptBuilder.BuildAsync(request, keywords, cancellationToken).ConfigureAwait(false);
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

        var cv = Parse(answer);
        LogAdapted(answer.Length, cv.Work?.Count ?? 0, cv.Meta?.AtsKeywords?.Count ?? 0);
        context.Artifacts.Set(ArtifactKeys.AdaptedCv, cv);

        if (response.Summary is { } summary)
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

    /// <summary>The keyword list only improves the prompt: any error but cancellation leaves the adaptation without it.</summary>
    private async Task<JobKeywords?> TryExtractKeywordsAsync(PipelineContext context, CancellationToken ct)
    {
        try
        {
            var keywords = await keywordExtractor.ExtractAsync(context, StepName, ct).ConfigureAwait(false);
            context.Artifacts.Set(ArtifactKeys.JobKeywords, keywords);
            return keywords;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            LogKeywordsNotExtracted(ex);
            return null;
        }
    }

    private static Task WriteAsync(DirectoryInfo directory, string fileName, string content, CancellationToken ct) =>
        File.WriteAllTextAsync(Path.Combine(directory.FullName, fileName), content, Utf8NoBom, ct);

    /// <summary>Forwards LLM client statuses as <see cref="StepState.Running"/> progress of this step.</summary>
    private sealed class StepMessageProgress(IProgress<StepProgress> progress) : IProgress<string>
    {
        public void Report(string value) => progress.Report(new StepProgress(StepName, StepState.Running, value));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Prompt {PromptVersion} built for provider {ProviderId}, agent {AgentId}, model {ModelId}")]
    private partial void LogPromptBuilt(string promptVersion, string providerId, string agentId, string modelId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vacancy keywords not extracted; adapting the CV without the list")]
    private partial void LogKeywordsNotExtracted(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "No vacancy text: the base CV is used without adaptation")]
    private partial void LogNoVacancy();

    [LoggerMessage(Level = LogLevel.Information, Message = "Adapted CV parsed: {AnswerChars} chars, {WorkCount} work item(s), {KeywordCount} ATS keyword(s)")]
    private partial void LogAdapted(int answerChars, int workCount, int keywordCount);
}
