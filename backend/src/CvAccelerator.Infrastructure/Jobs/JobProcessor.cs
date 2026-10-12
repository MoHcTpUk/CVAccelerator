using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Workspaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>
/// Runs queued jobs through the pipeline, at most <see cref="JobsOptions.MaxConcurrency"/> at a time.
/// No retries: a failed job stays <see cref="JobStatus.Failed"/>. Never lets an exception stop the host.
/// </summary>
public sealed partial class JobProcessor(
    IJobQueue queue,
    IJobStore store,
    IWorkspaceFactory workspaceFactory,
    IPipelineRunner pipelineRunner,
    PdfFileNameBuilder fileNameBuilder,
    IOptions<JobsOptions> options,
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

    /// <summary>Processes one job. Exposed for tests; never throws.</summary>
    internal async ValueTask ProcessAsync(JobId id, CancellationToken ct)
    {
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["JobId"] = id.ToString() });

        try
        {
            var request = await store.GetRequestAsync(id, ct).ConfigureAwait(false);
            if (request is null)
            {
                LogJobMissing(id);
                return;
            }

            await store.UpdateAsync(
                id,
                s => s with { Status = JobStatus.Running, StartedAt = timeProvider.GetUtcNow() },
                ct).ConfigureAwait(false);
            LogJobStarted(request.AgentId, request.ModelId);

            await using var workspace = await workspaceFactory.CreateAsync(id, ct).ConfigureAwait(false);

            var context = new PipelineContext
            {
                JobId = id,
                Request = request,
                WorkDir = workspace.Directory,
                Progress = new SyncProgress<StepProgress>(p => ApplyProgress(id, p)),
            };

            var result = await pipelineRunner.RunAsync(context, ct).ConfigureAwait(false);

            if (result.Succeeded)
                await CompleteAsync(id, context, ct).ConfigureAwait(false);
            else
                await FailAsync(id, result.Error!).ConfigureAwait(false);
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
        var fileName = fileNameBuilder.Build(cv);

        await store.SavePdfAsync(id, pdf, ct).ConfigureAwait(false);
        var snapshot = await store.UpdateAsync(
            id,
            s => s with
            {
                Status = JobStatus.Succeeded,
                FinishedAt = timeProvider.GetUtcNow(),
                CurrentStep = null,
                PdfFileName = fileName,
            },
            ct).ConfigureAwait(false);

        LogJobSucceeded(fileName, pdf.Length, (long)(snapshot.FinishedAt - snapshot.StartedAt)!.Value.TotalMilliseconds);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Job started: agent {AgentId}, model {ModelId}")]
    private partial void LogJobStarted(string agentId, string modelId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job succeeded: {FileName}, {PdfBytes} bytes, {ElapsedMs} ms")]
    private partial void LogJobSucceeded(string fileName, int pdfBytes, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Job failed at step {Step}: {ErrorMessage}")]
    private partial void LogJobFailed(string step, string errorMessage);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job processing failed outside the pipeline")]
    private partial void LogJobCrashed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to update the job state")]
    private partial void LogStoreUpdateFailed(Exception exception);
}
