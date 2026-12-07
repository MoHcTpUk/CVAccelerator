using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Adaptation;

/// <summary>
/// Checkpoint before adaptation: extracts the vacancy's terms with an LLM (<see cref="JobKeywordExtractor"/>) and, when
/// the request asks for a skill choice (<see cref="AdaptationRequest.SelectSkills"/>), pauses the pipeline until the
/// user makes it; the choice is put in as <see cref="ArtifactKeys.SkillSelection"/> on resume. The terms only improve
/// the adaptation: without a vacancy the LLM is not called, and an extraction error leaves the job without terms (and
/// without a pause), with a warning in the step's progress. In the LLM-free mode (<see cref="CopyBaseCvStep"/> in
/// <c>Pipeline:Steps</c>) the step does nothing: there is no adaptation to choose skills for. A regeneration with an
/// edited choice (<see cref="AdaptationRequest.PresetSkills"/>) takes the terms and the choice from the request.
/// </summary>
/// <param name="pipeline">The configured steps; <c>null</c> — the LLM-free mode is not detected.</param>
public sealed partial class ExtractKeywordsStep(
    JobKeywordExtractor keywordExtractor,
    ILogger<ExtractKeywordsStep> logger,
    IOptions<PipelineOptions>? pipeline = null) : IPipelineCheckpoint
{
    public const string StepName = CheckpointSteps.ExtractKeywords;

    public const string AwaitingMessage = JobSnapshot.AwaitingSkillsMessage;

    public const string NoVacancyMessage = "Вакансия не указана: навыки не извлекаются";

    public const string NoAdaptationMessage = "Адаптация выключена (copy-base-cv): навыки не извлекаются";

    public const string NotExtractedMessage = "Навыки вакансии не извлечены, адаптация пойдёт без них";

    public const string PresetMessage = "Навыки и выбор взяты из предыдущего запуска";

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.JobKeywords, ArtifactKeys.SkillSelection];

    public async Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrWhiteSpace(context.Request.VacancyText))
        {
            context.Progress.Report(new StepProgress(StepName, StepState.Running, NoVacancyMessage));
            return;
        }

        if (LlmFree)
        {
            context.Progress.Report(new StepProgress(StepName, StepState.Running, NoAdaptationMessage));
            return;
        }

        if (context.Request.PresetSkills is { } preset)
        {
            // A regeneration with an edited choice: the terms and the choice are given, nothing to extract or ask.
            context.Artifacts.Set(ArtifactKeys.JobKeywords, preset.Keywords);
            context.Artifacts.Set(ArtifactKeys.SkillSelection, preset.Selection);
            context.Progress.Report(new StepProgress(StepName, StepState.Running, $"{PresetMessage}. {DescribeChoice(preset.Selection)}"));
            return;
        }

        JobKeywords keywords;
        try
        {
            keywords = await keywordExtractor.ExtractAsync(context, StepName, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogKeywordsNotExtracted(ex);
            context.Progress.Report(new StepProgress(StepName, StepState.Running, $"{NotExtractedMessage}: {ex.Message}"));
            return;
        }

        if (!context.Request.SelectSkills)
        {
            context.Artifacts.Set(ArtifactKeys.JobKeywords, keywords.WithCheckedInCv(context.Request.BaseCv));
            context.Progress.Report(new StepProgress(StepName, StepState.Running, Describe(keywords)));
            return;
        }

        // The user chooses from what the prompts can take: safe terms, each once; the ones the base CV has come pre-selected.
        var choice = keywords.Sanitized().WithCheckedInCv(context.Request.BaseCv);
        context.Artifacts.Set(ArtifactKeys.JobKeywords, choice);
        if (choice.AllTerms().Count == 0)
        {
            context.Progress.Report(new StepProgress(StepName, StepState.Running, NotExtractedMessage));
            return;
        }

        context.RequestPause(AwaitingMessage);
    }

    /// <summary>The base CV goes on as is (<see cref="CopyBaseCvStep"/>): no LLM call, no skill choice.</summary>
    private bool LlmFree =>
        pipeline?.Value.Steps.Contains(CopyBaseCvStep.StepName, StringComparer.Ordinal) == true;

    private static string Describe(JobKeywords keywords) =>
        $"Извлечено навыков: {keywords.AllTerms().Count}";

    /// <summary>"Выбрано навыков: 3 из 10, исключено: 1", as on the confirmation of the choice.</summary>
    public static string DescribeChoice(SkillSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        var total = selection.Selected.Count + selection.Unselected.Count + selection.Excluded.Count;
        return $"Выбрано навыков: {selection.Selected.Count} из {total}"
            + (selection.Excluded.Count > 0 ? $", исключено: {selection.Excluded.Count}" : "");
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vacancy keywords not extracted; adapting the CV without the list")]
    private partial void LogKeywordsNotExtracted(Exception exception);
}
