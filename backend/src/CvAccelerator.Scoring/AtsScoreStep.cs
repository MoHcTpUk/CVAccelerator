using System.Text;
using System.Text.Json;
using CvAccelerator.Adaptation;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Scoring;

/// <summary>
/// Scores the final CV and the base CV against keywords an LLM extracts from the vacancy. The score is optional: only
/// cancellation stops the job, any other error leaves it without a score and the PDF is still built.
/// </summary>
public sealed partial class AtsScoreStep(
    PromptBuilder promptBuilder,
    ILlmClient llmClient,
    ILogger<AtsScoreStep> logger) : IPipelineStep
{
    public const string StepName = "ats-score";

    /// <summary>Debug directory inside the job working directory: prompt, inputs and the raw answer.</summary>
    public const string DirectoryName = "ats-score";

    public const string NotCalculatedPrefix = "Score не рассчитан: ";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [ArtifactKeys.AdaptedCv];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.AtsScore];

    public async Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrWhiteSpace(context.Request.VacancyText))
        {
            Report(context, NotCalculatedPrefix + "вакансия не указана");
            return;
        }

        try
        {
            var keywords = await ExtractKeywordsAsync(context, cancellationToken).ConfigureAwait(false);
            var master = ScoringResume.From(context.Request.BaseCv);
            var final = ResumeMatcherScorer.Score(ScoringResume.From(context.Artifacts.Get(ArtifactKeys.AdaptedCv)), keywords, master);
            var baseScore = ResumeMatcherScorer.Score(master, keywords, master);

            context.Artifacts.Set(
                ArtifactKeys.AtsScore,
                new AtsScoreResult(final.Overall, baseScore.Overall, final.SubScores, final.MissingKeywords, final.InjectableKeywords));
            LogScored(baseScore.Overall, final.Overall);
            Report(context, $"Score: {baseScore.Overall:0.#} → {final.Overall:0.#}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogNotCalculated(ex);
            Report(context, NotCalculatedPrefix + ex.Message);
        }
    }

    internal static JobKeywords ParseKeywords(string answer)
    {
        var keywords = JsonSerializer.Deserialize<JobKeywords>(
            CvAdaptationStep.StripFence(answer.Trim().TrimStart('﻿').Trim()))
            ?? throw new InvalidDataException("модель вернула пустой ответ");

        return (keywords.RequiredSkills?.Count ?? 0) + (keywords.PreferredSkills?.Count ?? 0) + (keywords.Keywords?.Count ?? 0) > 0
            ? keywords
            : throw new InvalidDataException("модель не нашла в вакансии ключевых слов");
    }

    private async Task<JobKeywords> ExtractKeywordsAsync(PipelineContext context, CancellationToken ct)
    {
        var request = context.Request;
        var prompt = await promptBuilder.BuildExtractKeywordsAsync(request.VacancyText, ct).ConfigureAwait(false);

        var directory = Directory.CreateDirectory(Path.Combine(context.WorkDir.FullName, DirectoryName));
        await WriteAsync(directory, CvAdaptationStep.PromptFileName, prompt.Text, ct).ConfigureAwait(false);
        foreach (var attachment in prompt.Attachments)
            await WriteAsync(directory, attachment.FileName, attachment.Content, ct).ConfigureAwait(false);

        Report(context, "Извлекаю требования из вакансии…");
        var response = await llmClient.CompleteAsync(
            new LlmRequest
            {
                Prompt = prompt.Text,
                Attachments = prompt.Attachments,
                OutputFileName = prompt.OutputFileName,
                ProviderId = request.ProviderId,
                AgentId = request.AgentId,
                ModelId = request.ModelId,
                CorrelationId = context.JobId.ToString(),
                Progress = new StepMessageProgress(context.Progress),
            },
            ct).ConfigureAwait(false);

        await WriteAsync(directory, prompt.OutputFileName, response.Content, ct).ConfigureAwait(false);
        return ParseKeywords(response.Content);
    }

    private static void Report(PipelineContext context, string message) =>
        context.Progress.Report(new StepProgress(StepName, StepState.Running, message));

    private static Task WriteAsync(DirectoryInfo directory, string fileName, string content, CancellationToken ct) =>
        File.WriteAllTextAsync(Path.Combine(directory.FullName, fileName), content, Utf8NoBom, ct);

    /// <summary>Forwards LLM client statuses as <see cref="StepState.Running"/> progress of this step.</summary>
    private sealed class StepMessageProgress(IProgress<StepProgress> progress) : IProgress<string>
    {
        public void Report(string value) => progress.Report(new StepProgress(StepName, StepState.Running, value));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "ATS score: base CV {BaseScore}, final CV {FinalScore}")]
    private partial void LogScored(double baseScore, double finalScore);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ATS score not calculated; the job goes on without it")]
    private partial void LogNotCalculated(Exception exception);
}
