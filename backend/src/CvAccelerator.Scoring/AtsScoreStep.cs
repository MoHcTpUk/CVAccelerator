using CvAccelerator.Adaptation;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Scoring;

/// <summary>
/// Scores the final CV and the base CV against keywords an LLM extracts from the vacancy. The score is optional: only
/// cancellation stops the job, any other error leaves it without a score and the PDF is still built.
/// </summary>
public sealed partial class AtsScoreStep(
    JobKeywordExtractor keywordExtractor,
    ILogger<AtsScoreStep> logger) : IPipelineStep
{
    public const string StepName = "ats-score";

    public const string NotCalculatedPrefix = "Score не рассчитан: ";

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
            // The terms the CV was adapted to; extracted here only if the "adapt" step has none to pass on.
            var keywords = context.Artifacts.TryGet(ArtifactKeys.JobKeywords, out var extracted)
                ? extracted
                : await keywordExtractor.ExtractAsync(context, StepName, cancellationToken).ConfigureAwait(false);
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

    private static void Report(PipelineContext context, string message) =>
        context.Progress.Report(new StepProgress(StepName, StepState.Running, message));

    [LoggerMessage(Level = LogLevel.Information, Message = "ATS score: base CV {BaseScore}, final CV {FinalScore}")]
    private partial void LogScored(double baseScore, double finalScore);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ATS score not calculated; the job goes on without it")]
    private partial void LogNotCalculated(Exception exception);
}
