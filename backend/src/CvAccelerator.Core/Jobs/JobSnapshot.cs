using System.ComponentModel;
using System.Text.Json.Serialization;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Core.Jobs;

public enum JobStatus
{
    Queued,
    Running,

    /// <summary>The pipeline is paused at <see cref="JobSnapshot.PausedAtStep"/> until the user approves the CV.</summary>
    AwaitingReview,

    /// <summary>
    /// The pipeline is paused at <see cref="JobSnapshot.PausedAtStep"/> ("extract-keywords") until the user chooses the
    /// vacancy skills (<see cref="JobSnapshot.SkillSelection"/>).
    /// </summary>
    AwaitingSkills,
    Succeeded,
    Failed,

    /// <summary>Stopped by the user (<see cref="JobSnapshot.Cancel"/>).</summary>
    Cancelled,
}

public enum JobStepStatus
{
    Pending,
    Running,
    Succeeded,
    Failed,
}

public sealed record JobStepSnapshot(
    string Name,
    JobStepStatus Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    string? Message)
{
    /// <summary>Set once the step's result is saved (<see cref="IJobStore.SaveStepArtifactAsync"/>).</summary>
    public string? ArtifactFileName { get; init; }

    /// <summary>The step's report of what it did (<see cref="StepProgress.Summary"/>).</summary>
    public string? Summary { get; init; }
}

/// <summary>Immutable job state. Job status transitions are made by the job processor, not by <see cref="Apply"/>.</summary>
public sealed record JobSnapshot
{
    public const string CancelledMessage = "Выполнение отменено";
    public const string AwaitingReviewMessage = "Ожидает проверки изменений";
    public const string AwaitingSkillsMessage = "Ожидает выбора навыков";

    public required JobId Id { get; init; }
    public required JobStatus Status { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public required string ProviderId { get; init; }
    public string? AgentId { get; init; }
    public required string ModelId { get; init; }
    public string? CompanyName { get; init; }
    public string? VacancyUrl { get; init; }

    /// <summary>
    /// <see cref="AdaptationRequest.OnePage"/>, for the UI's step label; a job saved before the flag existed reads as
    /// <c>true</c>.
    /// </summary>
    public bool OnePage { get; init; } = true;

    /// <summary>
    /// <see cref="AdaptationRequest.Invention"/>, for the UI's caption of the skill choice; <c>null</c> forbids everything
    /// (and for jobs saved before it was kept).
    /// </summary>
    public InventionPolicy? Invention { get; init; }

    public required IReadOnlyList<JobStepSnapshot> Steps { get; init; }
    public string? CurrentStep { get; init; }
    public PipelineError? Error { get; init; }
    public string? PdfFileName { get; init; }

    /// <summary>Step the pipeline paused at; kept after approval so the processor resumes after it.</summary>
    public string? PausedAtStep { get; init; }

    /// <summary>
    /// When the job entered <see cref="JobStatus.AwaitingReview"/> or <see cref="JobStatus.AwaitingSkills"/>; an
    /// abandoned pause expires from here.
    /// </summary>
    public DateTimeOffset? PausedAt { get; init; }

    /// <summary>The name <see cref="PausedAt"/> had before; read from jobs saved with it, never written.</summary>
    [JsonInclude]
    [JsonPropertyName("reviewRequestedAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    private DateTimeOffset? LegacyReviewRequestedAt
    {
        get => null;
        init => PausedAt ??= value;
    }

    /// <summary>
    /// The user's «Описание правок»: the approved CV is refined by an agent before the job goes back to review.
    /// <c>null</c> — the job goes on to the PDF.
    /// </summary>
    public string? RefinementPrompt { get; init; }

    /// <summary>Set once the result is recorded in the application history (<see cref="Applications.IApplicationStore"/>).</summary>
    public long? ApplicationId { get; init; }

    /// <summary>Match of the CV on review (then the approved one) with the vacancy; <c>null</c> until calculated, or when it could not be.</summary>
    public AtsScoreResult? AtsScore { get; init; }

    /// <summary>Vacancy terms the CV was adapted to, kept across the review pause so every rescoring uses the same ones.</summary>
    public JobKeywords? JobKeywords { get; init; }

    /// <summary>
    /// Visible characters (<see cref="Cv.CvTextLength"/>) of the CV on review, then of the approved one; <c>null</c> until
    /// counted (jobs saved before it existed).
    /// </summary>
    public int? CvLength { get; init; }

    /// <summary>The limit <see cref="CvLength"/> is held to; <c>null</c> without the one-page limit (<see cref="OnePage"/>).</summary>
    public int? CvLengthLimit { get; init; }

    /// <summary>The user's choice of vacancy skills; <c>null</c> for a job without one.</summary>
    public SkillSelection? SkillSelection { get; init; }

    /// <summary>
    /// Unselected skills left in the text of the CV on review, then of the approved one; <c>null</c> without a choice.
    /// </summary>
    public IReadOnlyList<SkillViolation>? SkillViolations { get; init; }

    public static JobSnapshot CreateQueued(
        JobId id,
        AdaptationRequest request,
        IEnumerable<string> stepNames,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(stepNames);

        return new JobSnapshot
        {
            Id = id,
            Status = JobStatus.Queued,
            CreatedAt = now,
            ProviderId = request.ProviderId,
            AgentId = request.AgentId,
            ModelId = request.ModelId,
            CompanyName = request.CompanyName,
            VacancyUrl = request.VacancyUrl,
            OnePage = request.OnePage,
            Invention = request.Invention,
            // A preset choice is known up front: the UI shows it before the job runs.
            JobKeywords = request.PresetSkills?.Keywords,
            SkillSelection = request.PresetSkills?.Selection,
            Steps = [.. stepNames.Select(name => new JobStepSnapshot(name, JobStepStatus.Pending, null, null, null))],
        };
    }

    /// <summary>Marks the job cancelled; a step that was running (or waiting for the user) is marked failed.</summary>
    public JobSnapshot Cancel(DateTimeOffset now) => this with
    {
        Status = JobStatus.Cancelled,
        FinishedAt = now,
        CurrentStep = null,
        PausedAt = null,
        Steps = [.. Steps.Select(s => s.Status == JobStepStatus.Running
            ? s with { Status = JobStepStatus.Failed, FinishedAt = now, Message = CancelledMessage }
            : s)],
    };

    /// <summary>
    /// Sends a succeeded job back to its review checkpoint: the checkpoint is open again and the steps after it start
    /// over, so the PDF is built anew once the CV is approved. Used by the approval of a succeeded job.
    /// </summary>
    public JobSnapshot ReopenReview(string reviewStep, string reviewMessage, DateTimeOffset now)
    {
        var reviewIndex = Steps.Select(s => s.Name).ToList().IndexOf(reviewStep);
        if (reviewIndex < 0)
            throw new InvalidOperationException($"Job has no '{reviewStep}' step.");

        return this with
        {
            Status = JobStatus.AwaitingReview,
            FinishedAt = null,
            CurrentStep = reviewStep,
            PausedAtStep = reviewStep,
            PausedAt = now,
            Steps = [.. Steps.Select((s, i) => i == reviewIndex
                ? s with { Status = JobStepStatus.Running, FinishedAt = null, Message = reviewMessage }
                : i > reviewIndex
                    ? s with { Status = JobStepStatus.Pending, StartedAt = null, FinishedAt = null, Message = null, Summary = null, ArtifactFileName = null }
                    : s)],
        };
    }

    /// <summary>Applies step progress. Pure function; progress for an unknown step is ignored.</summary>
    public JobSnapshot Apply(StepProgress progress, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(progress);

        var index = -1;
        for (var i = 0; i < Steps.Count; i++)
        {
            if (string.Equals(Steps[i].Name, progress.Step, StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
            return this;

        var step = Steps[index];
        var updated = progress.State switch
        {
            StepState.Started => step with
            {
                Status = JobStepStatus.Running,
                StartedAt = now,
                FinishedAt = null,
                Message = progress.Message,
                Summary = null,
            },
            StepState.Running => step with { Message = progress.Message ?? step.Message },
            StepState.Succeeded => step with
            {
                Status = JobStepStatus.Succeeded,
                FinishedAt = now,
                Message = progress.Message ?? step.Message,
            },
            StepState.Failed => step with
            {
                Status = JobStepStatus.Failed,
                FinishedAt = now,
                Message = progress.Message ?? step.Message,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(progress), progress.State, "Unknown step state."),
        };

        if (progress.Summary is not null)
            updated = updated with { Summary = progress.Summary };

        var steps = Steps.ToArray();
        steps[index] = updated;

        var currentStep = progress.State is StepState.Started or StepState.Running
            ? progress.Step
            : steps.FirstOrDefault(s => s.Status == JobStepStatus.Running)?.Name;

        return this with { Steps = steps, CurrentStep = currentStep };
    }
}
