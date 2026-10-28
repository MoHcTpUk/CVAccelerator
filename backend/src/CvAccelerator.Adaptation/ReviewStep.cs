using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Adaptation;

/// <summary>
/// Checkpoint after adaptation: when the request asks for a review, the pipeline pauses here until the user approves
/// (and possibly edits) the adapted CV; the approved CV replaces the "adapted-cv" artifact on resume.
/// </summary>
public sealed class ReviewStep : IPipelineCheckpoint
{
    public const string StepName = "review";

    public const string AwaitingMessage = JobSnapshot.AwaitingReviewMessage;

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [ArtifactKeys.AdaptedCv];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.AdaptedCv];

    public Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Request.ReviewRequired)
            context.RequestPause(AwaitingMessage);

        return Task.CompletedTask;
    }
}
