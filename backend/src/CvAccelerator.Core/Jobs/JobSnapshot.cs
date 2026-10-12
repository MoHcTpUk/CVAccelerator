using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Core.Jobs;

public enum JobStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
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
    string? Message);

/// <summary>Immutable job state. Job status transitions are made by the job processor, not by <see cref="Apply"/>.</summary>
public sealed record JobSnapshot
{
    public required JobId Id { get; init; }
    public required JobStatus Status { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public required string AgentId { get; init; }
    public required string ModelId { get; init; }
    public required IReadOnlyList<JobStepSnapshot> Steps { get; init; }
    public string? CurrentStep { get; init; }
    public PipelineError? Error { get; init; }
    public string? PdfFileName { get; init; }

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
            AgentId = request.AgentId,
            ModelId = request.ModelId,
            Steps = [.. stepNames.Select(name => new JobStepSnapshot(name, JobStepStatus.Pending, null, null, null))],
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

        var steps = Steps.ToArray();
        steps[index] = updated;

        var currentStep = progress.State is StepState.Started or StepState.Running
            ? progress.Step
            : steps.FirstOrDefault(s => s.Status == JobStepStatus.Running)?.Name;

        return this with { Steps = steps, CurrentStep = currentStep };
    }
}
