using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Adaptation;

/// <summary>
/// Checkpoint after adaptation: scores the adapted CV and, when the request asks for a review, pauses the pipeline
/// until the user approves (and possibly edits) it; the approved CV replaces the "adapted-cv" artifact on resume.
/// The score is optional: only cancellation stops the job, any other error leaves it without a score. With the user's
/// skill choice the CV is scored on the selected terms only.
/// </summary>
public sealed partial class ReviewStep(
    JobKeywordExtractor keywordExtractor,
    ICvScorer scorer,
    ILogger<ReviewStep> logger) : IPipelineCheckpoint
{
    public const string StepName = CheckpointSteps.Review;

    public const string AwaitingMessage = JobSnapshot.AwaitingReviewMessage;

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [ArtifactKeys.AdaptedCv];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.JobKeywords, ArtifactKeys.AtsScore, ArtifactKeys.AdaptedCv];

    public async Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var keywords = await GetKeywordsAsync(context, cancellationToken).ConfigureAwait(false);
        // With the user's skill choice only the selected terms count: an unselected one is left out on purpose.
        if (keywords is not null && context.Artifacts.TryGet(ArtifactKeys.SkillSelection, out var selection))
            keywords = keywords.Restrict(selection);
        if (scorer.TryScore(context.Request.BaseCv, context.Artifacts.Get(ArtifactKeys.AdaptedCv), keywords) is { } score)
            context.Artifacts.Set(ArtifactKeys.AtsScore, score);

        if (context.Request.ReviewRequired)
            context.RequestPause(AwaitingMessage);
    }

    /// <summary>The terms the CV was adapted to; extracted here only if the "adapt" step has none to pass on.</summary>
    private async Task<JobKeywords?> GetKeywordsAsync(PipelineContext context, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(context.Request.VacancyText))
            return null;
        if (context.Artifacts.TryGet(ArtifactKeys.JobKeywords, out var extracted))
            return extracted;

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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vacancy keywords not extracted; the job goes on without an ATS score")]
    private partial void LogKeywordsNotExtracted(Exception exception);
}
