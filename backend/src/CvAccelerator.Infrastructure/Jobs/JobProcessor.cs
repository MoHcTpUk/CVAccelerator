using System.Text;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;
using CvAccelerator.Core.Workspaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>
/// Runs queued jobs through the pipeline, at most <see cref="JobsOptions.MaxConcurrency"/> at a time.
/// No retries: a failed job stays <see cref="JobStatus.Failed"/>. Never lets an exception stop the host.
/// A job paused for review is enqueued again after approval and resumes after the paused step. If the approval came
/// with «Описание правок», the approved CV is refined by an agent first and the job pauses for review again. Either
/// way the CV changed, so it is scored again on the vacancy keywords saved at the pause (only the selected ones, when the
/// user chose the vacancy skills) and its skill violations are counted again.
/// A job paused for the skill choice ("extract-keywords") resumes with the saved keywords and the user's choice and
/// needs no approved CV.
/// A job cancelled by the user (<see cref="RunningJobs"/>) ends <see cref="JobStatus.Cancelled"/>; one cancelled while
/// queued is skipped.
/// </summary>
public sealed partial class JobProcessor(
    IJobQueue queue,
    IJobStore store,
    IWorkspaceFactory workspaceFactory,
    IPipelineRunner pipelineRunner,
    ICvRefiner cvRefiner,
    ICvScorer cvScorer,
    PdfFileNameBuilder fileNameBuilder,
    RunningJobs runningJobs,
    IOptions<JobsOptions> options,
    IOptions<CompressOptions> compressOptions,
    TimeProvider timeProvider,
    ILogger<JobProcessor> logger) : BackgroundService
{
    /// <summary>Step name of errors that happen outside the pipeline (workspace, store, ...).</summary>
    public const string JobStepName = "job";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, options.Value.MaxConcurrency),
            CancellationToken = stoppingToken,
        };

        try
        {
            await Parallel.ForEachAsync(queue.DequeueAllAsync(stoppingToken), parallelOptions, ProcessAsync)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Processes one job; never throws.</summary>
    internal async ValueTask ProcessAsync(JobId id, CancellationToken ct)
    {
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["JobId"] = id.ToString() });
        // Registered before the job is marked running, so a cancel request that sees it running reaches the pipeline.
        using var running = runningJobs.Start(id, ct);
        var jobCt = running.Token;
        bool CancelledByUser() => jobCt.IsCancellationRequested && !ct.IsCancellationRequested;

        try
        {
            var request = await store.GetRequestAsync(id, jobCt).ConfigureAwait(false);
            if (request is null)
            {
                LogJobMissing(id);
                return;
            }

            var snapshot = await store.UpdateAsync(
                id,
                s => s.Status == JobStatus.Queued
                    ? s with { Status = JobStatus.Running, StartedAt = s.StartedAt ?? timeProvider.GetUtcNow() }
                    : s,
                jobCt).ConfigureAwait(false);
            if (snapshot.Status != JobStatus.Running)
            {
                LogJobSkipped(snapshot.Status);
                return;
            }

            var resumeAfter = snapshot.PausedAtStep;
            var afterSkills = resumeAfter == CheckpointSteps.ExtractKeywords;
            var approvedCv = resumeAfter is null || afterSkills
                ? null
                : await store.GetApprovedCvAsync(id, jobCt).ConfigureAwait(false);
            if (resumeAfter is not null && !afterSkills && approvedCv is null)
                throw new InvalidOperationException($"Job resumes after '{resumeAfter}' but has no approved CV.");

            if (resumeAfter is null)
                LogJobStarted(request.ProviderId, request.AgentId ?? "-", request.ModelId);
            else
                LogJobResumed(resumeAfter);

            await using var workspace = await workspaceFactory.CreateAsync(id, jobCt).ConfigureAwait(false);

            if (snapshot.RefinementPrompt is { } instructions)
            {
                await RefineAsync(id, request, approvedCv!, instructions, snapshot, resumeAfter!, workspace.Directory, jobCt)
                    .ConfigureAwait(false);
                return;
            }

            var context = new PipelineContext
            {
                JobId = id,
                Request = request,
                WorkDir = workspace.Directory,
                Progress = new SyncProgress<StepProgress>(p => ApplyProgress(id, p)),
                ResumeAfterStep = resumeAfter,
                StepSucceeded = async (step, artifacts, _) =>
                {
                    await SaveStepArtifactAsync(id, step.Name, step.Writes, artifacts).ConfigureAwait(false);
                    if (step.Name == CheckpointSteps.ExtractKeywords)
                        await SaveKeywordsAsync(id, artifacts).ConfigureAwait(false);
                },
            };
            if (afterSkills)
            {
                // The checkpoint is skipped on resume: its results are the saved terms and the user's choice.
                if (snapshot.JobKeywords is { } keywords)
                    context.Artifacts.Set(ArtifactKeys.JobKeywords, keywords);
                if (snapshot.SkillSelection is { } selection)
                    context.Artifacts.Set(ArtifactKeys.SkillSelection, selection);
            }
            else if (approvedCv is not null)
            {
                context.Artifacts.Set(ArtifactKeys.AdaptedCv, approvedCv);
                // The checkpoint is skipped on resume: its result is the approved CV.
                await SaveStepArtifactAsync(id, resumeAfter!, [ArtifactKeys.AdaptedCv], context.Artifacts).ConfigureAwait(false);
                // The user may have edited the CV: the score and the violations on review no longer describe it. The CV
                // itself is left as the user approved it: a term may have been kept on purpose.
                var atsScore = cvScorer.TryScore(request.BaseCv, approvedCv, ScoringKeywords(snapshot));
                if (atsScore is not null)
                    context.Artifacts.Set(ArtifactKeys.AtsScore, atsScore);
                var violations = snapshot.SkillSelection is { } selection
                    ? SkillSelectionGuard.FindViolations(approvedCv, selection)
                    : null;
                if (violations is not null)
                    context.Artifacts.Set(ArtifactKeys.SkillViolations, violations);
                await store.UpdateAsync(
                    id,
                    s => WithCvLength(s, approvedCv, request) with { AtsScore = atsScore, SkillViolations = violations },
                    jobCt).ConfigureAwait(false);
            }

            var result = await pipelineRunner.RunAsync(context, jobCt).ConfigureAwait(false);

            if (result.Succeeded)
                await CompleteAsync(id, context, jobCt).ConfigureAwait(false);
            else if (result.PausedAtStep is { } pausedAt)
                await PauseAsync(id, pausedAt, context, jobCt).ConfigureAwait(false);
            else if (CancelledByUser())
                await CancelAsync(id).ConfigureAwait(false);
            else
                await FailAsync(id, result.Error!).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (CancelledByUser())
        {
            await CancelAsync(id).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            var message = ex is OperationCanceledException && ct.IsCancellationRequested
                ? "Выполнение отменено"
                : $"Внутренняя ошибка обработки задачи: {ex.Message}";
            LogJobCrashed(ex);
            await FailAsync(id, new PipelineError(JobStepName, message, ex.ToString())).ConfigureAwait(false);
        }
    }

    private async Task CompleteAsync(JobId id, PipelineContext context, CancellationToken ct)
    {
        var pdf = context.Artifacts.Get(ArtifactKeys.Pdf);
        context.Artifacts.TryGet(ArtifactKeys.AdaptedCv, out var cv);
        context.Artifacts.TryGet(ArtifactKeys.AtsScore, out var atsScore);
        var violations = context.Artifacts.TryGet(ArtifactKeys.SkillViolations, out var found) ? found : null;
        var fileName = fileNameBuilder.Build(cv);

        await store.SavePdfAsync(id, pdf, ct).ConfigureAwait(false);
        if (cv is not null)
            await store.SaveResultCvAsync(id, cv, ct).ConfigureAwait(false);
        var snapshot = await store.UpdateAsync(
            id,
            s => (cv is null ? s : WithCvLength(s, cv, context.Request)) with
            {
                Status = JobStatus.Succeeded,
                FinishedAt = timeProvider.GetUtcNow(),
                CurrentStep = null,
                PdfFileName = fileName,
                AtsScore = atsScore,
                SkillViolations = violations ?? s.SkillViolations,
            },
            ct).ConfigureAwait(false);

        LogJobSucceeded(fileName, pdf.Length, (long)(snapshot.FinishedAt - snapshot.StartedAt)!.Value.TotalMilliseconds);
    }

    private async Task PauseAsync(JobId id, string step, PipelineContext context, CancellationToken ct)
    {
        if (step == CheckpointSteps.ExtractKeywords)
        {
            await PauseForSkillsAsync(id, step, context, ct).ConfigureAwait(false);
            return;
        }

        var proposed = context.Artifacts.Get(ArtifactKeys.AdaptedCv);
        await store.SaveProposedCvAsync(id, proposed, ct).ConfigureAwait(false);
        context.Artifacts.TryGet(ArtifactKeys.JobKeywords, out var keywords);
        context.Artifacts.TryGet(ArtifactKeys.AtsScore, out var atsScore);
        var violations = context.Artifacts.TryGet(ArtifactKeys.SkillViolations, out var found) ? found : null;
        await store.UpdateAsync(
            id,
            s => WithCvLength(s, proposed, context.Request) with
            {
                Status = JobStatus.AwaitingReview,
                CurrentStep = step,
                PausedAtStep = step,
                JobKeywords = keywords,
                AtsScore = atsScore,
                SkillViolations = violations ?? s.SkillViolations,
                PausedAt = timeProvider.GetUtcNow(),
            },
            ct).ConfigureAwait(false);

        LogJobAwaitingReview(step);
    }

    /// <summary>Saves the extracted terms for the user to choose from; there is no CV yet.</summary>
    private async Task PauseForSkillsAsync(JobId id, string step, PipelineContext context, CancellationToken ct)
    {
        var keywords = context.Artifacts.Get(ArtifactKeys.JobKeywords);
        await store.UpdateAsync(
            id,
            s => s with
            {
                Status = JobStatus.AwaitingSkills,
                CurrentStep = step,
                PausedAtStep = step,
                JobKeywords = keywords,
                PausedAt = timeProvider.GetUtcNow(),
            },
            ct).ConfigureAwait(false);

        LogJobAwaitingSkills(step);
    }

    /// <summary>The terms the CV is scored on: only the selected ones when the user chose the vacancy skills.</summary>
    private static JobKeywords? ScoringKeywords(JobSnapshot snapshot) =>
        snapshot.SkillSelection is { } selection ? snapshot.JobKeywords?.Restrict(selection) : snapshot.JobKeywords;

    /// <summary>
    /// Refines the CV the user left on review and pauses at the review again. An agent error goes back to the review
    /// with its message: the job is not lost, the user can change the instructions and try again.
    /// </summary>
    private async Task RefineAsync(
        JobId id,
        AdaptationRequest request,
        CvDocument cv,
        string instructions,
        JobSnapshot snapshot,
        string step,
        DirectoryInfo workDir,
        CancellationToken ct)
    {
        var status = new SyncProgress<string>(message => ApplyProgress(id, new StepProgress(step, StepState.Running, message)));
        try
        {
            var refinement = await cvRefiner
                .RefineAsync(request, cv, instructions, snapshot.JobKeywords, snapshot.SkillSelection, workDir, id.ToString(), status, ct)
                .ConfigureAwait(false);
            await store.SaveProposedCvAsync(id, refinement.Cv, ct).ConfigureAwait(false);
            var atsScore = cvScorer.TryScore(request.BaseCv, refinement.Cv, ScoringKeywords(snapshot));
            await store.UpdateAsync(
                id,
                s => WithCvLength(s, refinement.Cv, request) with
                {
                    AtsScore = atsScore,
                    SkillViolations = refinement.SkillViolations ?? s.SkillViolations,
                },
                ct).ConfigureAwait(false);
            await SetAwaitingReviewAsync(
                id,
                step,
                new StepProgress(step, StepState.Running, JobSnapshot.AwaitingReviewMessage, Summary: refinement.Summary),
                ct);

            LogJobRefined(step);
        }
        catch (PipelineException ex)
        {
            LogRefinementFailed(ex.Message);
            await SetAwaitingReviewAsync(
                id,
                step,
                new StepProgress(step, StepState.Running, $"Доработка не удалась: {ex.Message}"),
                CancellationToken.None);
        }
    }

    /// <summary>The CV's visible length and, for a one-page job, the limit it is held to.</summary>
    private JobSnapshot WithCvLength(JobSnapshot snapshot, CvDocument cv, AdaptationRequest request) => snapshot with
    {
        CvLength = CvTextLength.Count(cv),
        CvLengthLimit = request.OnePage ? compressOptions.Value.MaxChars : null,
    };

    private async Task SetAwaitingReviewAsync(JobId id, string step, StepProgress progress, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        await store.UpdateAsync(
            id,
            s => s.Apply(progress, now) with
            {
                Status = JobStatus.AwaitingReview,
                CurrentStep = step,
                PausedAt = now,
                RefinementPrompt = null,
            },
            ct).ConfigureAwait(false);
    }

    /// <summary>Marks the job failed. Uses no cancellation token: the state must be recorded even on shutdown.</summary>
    private async Task FailAsync(JobId id, PipelineError error)
    {
        try
        {
            await store.UpdateAsync(
                id,
                s => s with
                {
                    Status = JobStatus.Failed,
                    FinishedAt = timeProvider.GetUtcNow(),
                    CurrentStep = null,
                    Error = error,
                },
                CancellationToken.None).ConfigureAwait(false);
            LogJobFailed(error.Step, error.Message);
        }
        catch (Exception ex)
        {
            LogStoreUpdateFailed(ex);
        }
    }

    /// <summary>Marks the job cancelled by the user. Uses no cancellation token: the job's token is already cancelled.</summary>
    private async Task CancelAsync(JobId id)
    {
        try
        {
            await store.UpdateAsync(id, s => s.Cancel(timeProvider.GetUtcNow()), CancellationToken.None).ConfigureAwait(false);
            LogJobCancelled();
        }
        catch (Exception ex)
        {
            LogStoreUpdateFailed(ex);
        }
    }

    /// <summary>
    /// Saves the last of <paramref name="writes"/> that has a file format as the step's downloadable result.
    /// Never throws: a missing download must not fail the job.
    /// </summary>
    private async Task SaveStepArtifactAsync(JobId id, string step, IEnumerable<ArtifactKey> writes, ArtifactBag artifacts)
    {
        try
        {
            artifacts.TryGet(ArtifactKeys.AdaptedCv, out var cv);
            var artifact = writes.Select(key => CreateArtifact(key, artifacts, cv)).LastOrDefault(a => a is not null);
            if (artifact is null)
                return;

            await store.SaveStepArtifactAsync(id, step, artifact, CancellationToken.None).ConfigureAwait(false);
            await store.UpdateAsync(
                id,
                s => s with { Steps = [.. s.Steps.Select(x => x.Name == step ? x with { ArtifactFileName = artifact.FileName } : x)] },
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogStepArtifactFailed(step, ex);
        }
    }

    /// <summary>
    /// Keeps the extracted terms (and a preset choice) on the job as soon as they are known, so the UI shows them on the
    /// "extract-keywords" step whatever the job's outcome, and the user can regenerate with an edited choice.
    /// </summary>
    private async Task SaveKeywordsAsync(JobId id, ArtifactBag artifacts)
    {
        if (!artifacts.TryGet(ArtifactKeys.JobKeywords, out var keywords))
            return;

        artifacts.TryGet(ArtifactKeys.SkillSelection, out var selection);
        try
        {
            await store.UpdateAsync(
                id,
                s => s with { JobKeywords = keywords, SkillSelection = selection ?? s.SkillSelection },
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogStepArtifactFailed(CheckpointSteps.ExtractKeywords, ex);
        }
    }

    private StepArtifact? CreateArtifact(ArtifactKey key, ArtifactBag artifacts, CvDocument? cv)
    {
        if (key == ArtifactKeys.AdaptedCv && artifacts.TryGet(ArtifactKeys.AdaptedCv, out var adapted))
            return new StepArtifact(fileNameBuilder.Build(adapted, ".json"), "application/json", Encoding.UTF8.GetBytes(CvJson.Serialize(adapted)));
        if (key == ArtifactKeys.Latex && artifacts.TryGet(ArtifactKeys.Latex, out var latex))
            return new StepArtifact(fileNameBuilder.Build(cv, ".tex"), "application/x-tex", Encoding.UTF8.GetBytes(latex.Source));
        if (key == ArtifactKeys.Pdf && artifacts.TryGet(ArtifactKeys.Pdf, out var pdf))
            return new StepArtifact(fileNameBuilder.Build(cv), "application/pdf", pdf);
        return null;
    }

    private void ApplyProgress(JobId id, StepProgress progress)
    {
        try
        {
            // Synchronous on purpose: progress must be stored in the order it is reported.
            store.UpdateAsync(id, s => s.Apply(progress, timeProvider.GetUtcNow())).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            LogStoreUpdateFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Job {JobId} not found in the store (expired?); skipped")]
    private partial void LogJobMissing(JobId jobId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job started: provider {ProviderId}, agent {AgentId}, model {ModelId}")]
    private partial void LogJobStarted(string providerId, string agentId, string modelId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job is {Status}, not queued; skipped")]
    private partial void LogJobSkipped(JobStatus status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job cancelled by the user")]
    private partial void LogJobCancelled();

    [LoggerMessage(Level = LogLevel.Information, Message = "Job resumed after step {Step}")]
    private partial void LogJobResumed(string step);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job paused at step {Step}, awaiting review")]
    private partial void LogJobAwaitingReview(string step);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job paused at step {Step}, awaiting the skill choice")]
    private partial void LogJobAwaitingSkills(string step);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job CV refined by an agent, awaiting review at step {Step}")]
    private partial void LogJobRefined(string step);

    [LoggerMessage(Level = LogLevel.Warning, Message = "CV refinement failed, back to review: {ErrorMessage}")]
    private partial void LogRefinementFailed(string errorMessage);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job succeeded: {FileName}, {PdfBytes} bytes, {ElapsedMs} ms")]
    private partial void LogJobSucceeded(string fileName, int pdfBytes, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Job failed at step {Step}: {ErrorMessage}")]
    private partial void LogJobFailed(string step, string errorMessage);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job processing failed outside the pipeline")]
    private partial void LogJobCrashed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to save the result of step {Step}")]
    private partial void LogStepArtifactFailed(string step, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to update the job state")]
    private partial void LogStoreUpdateFailed(Exception exception);
}
