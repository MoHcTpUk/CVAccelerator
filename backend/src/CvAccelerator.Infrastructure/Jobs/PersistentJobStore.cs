using System.Text.Json;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Infrastructure.Database;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>
/// <see cref="InMemoryJobStore"/> that also keeps succeeded jobs in PostgreSQL (table <c>finished_jobs</c>), so that
/// after a restart of the API the result is still shown and can be marked «Отправлено». A job missing from memory is
/// loaded from the database on the first access; it expires after <see cref="JobsOptions.Ttl"/> as before. Jobs that
/// were running or awaiting review are not kept. A database error is logged and does not fail the job.
/// </summary>
public sealed partial class PersistentJobStore(
    InMemoryJobStore memory,
    PostgresDatabase database,
    IOptions<JobsOptions> options,
    TimeProvider timeProvider,
    ILogger<PersistentJobStore> logger) : IJobStore
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public Task CreateAsync(JobSnapshot snapshot, AdaptationRequest request, CancellationToken ct = default) =>
        memory.CreateAsync(snapshot, request, ct);

    public async Task<JobSnapshot?> GetAsync(JobId id, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(id, ct).ConfigureAwait(false);
        return await memory.GetAsync(id, ct).ConfigureAwait(false);
    }

    public async Task<AdaptationRequest?> GetRequestAsync(JobId id, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(id, ct).ConfigureAwait(false);
        return await memory.GetRequestAsync(id, ct).ConfigureAwait(false);
    }

    public async Task<JobSnapshot> UpdateAsync(JobId id, Func<JobSnapshot, JobSnapshot> update, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(id, ct).ConfigureAwait(false);
        var before = await memory.GetAsync(id, ct).ConfigureAwait(false);
        var updated = await memory.UpdateAsync(id, update, ct).ConfigureAwait(false);
        if (updated.Status == JobStatus.Succeeded)
            await SaveAsync(id).ConfigureAwait(false);
        else if (before?.Status == JobStatus.Succeeded)
            await DeleteAsync(id).ConfigureAwait(false); // Sent back to review: the PDF will be built anew.
        return updated;
    }

    public Task SavePdfAsync(JobId id, byte[] pdf, CancellationToken ct = default) => memory.SavePdfAsync(id, pdf, ct);

    public async Task<byte[]?> GetPdfAsync(JobId id, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(id, ct).ConfigureAwait(false);
        return await memory.GetPdfAsync(id, ct).ConfigureAwait(false);
    }

    public Task SaveProposedCvAsync(JobId id, CvDocument cv, CancellationToken ct = default) =>
        memory.SaveProposedCvAsync(id, cv, ct);

    public async Task<CvDocument?> GetProposedCvAsync(JobId id, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(id, ct).ConfigureAwait(false);
        return await memory.GetProposedCvAsync(id, ct).ConfigureAwait(false);
    }

    public Task SaveApprovedCvAsync(JobId id, CvDocument cv, CancellationToken ct = default) =>
        memory.SaveApprovedCvAsync(id, cv, ct);

    public async Task<CvDocument?> GetApprovedCvAsync(JobId id, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(id, ct).ConfigureAwait(false);
        return await memory.GetApprovedCvAsync(id, ct).ConfigureAwait(false);
    }

    public Task SaveResultCvAsync(JobId id, CvDocument cv, CancellationToken ct = default) =>
        memory.SaveResultCvAsync(id, cv, ct);

    public async Task<CvDocument?> GetResultCvAsync(JobId id, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(id, ct).ConfigureAwait(false);
        return await memory.GetResultCvAsync(id, ct).ConfigureAwait(false);
    }

    public Task SaveStepArtifactAsync(JobId id, string step, StepArtifact artifact, CancellationToken ct = default) =>
        memory.SaveStepArtifactAsync(id, step, artifact, ct);

    public async Task<StepArtifact?> GetStepArtifactAsync(JobId id, string step, CancellationToken ct = default)
    {
        await EnsureLoadedAsync(id, ct).ConfigureAwait(false);
        return await memory.GetStepArtifactAsync(id, step, ct).ConfigureAwait(false);
    }

    /// <summary>Deletes saved jobs whose TTL has elapsed. Returns the number of deleted jobs.</summary>
    public async Task<int> DeleteExpiredAsync(CancellationToken ct)
    {
        var before = timeProvider.GetUtcNow() - options.Value.Ttl;
        await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM finished_jobs WHERE finished_at < @before",
            new { before }, cancellationToken: ct)).ConfigureAwait(false);
    }

    private async Task EnsureLoadedAsync(JobId id, CancellationToken ct)
    {
        if (await memory.GetAsync(id, ct).ConfigureAwait(false) is not null)
            return;

        try
        {
            await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
            var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
                "SELECT state::text AS State, pdf AS Pdf FROM finished_jobs WHERE job_id = @jobId",
                new { jobId = id.ToString() }, cancellationToken: ct)).ConfigureAwait(false);
            if (row is null)
                return;

            var state = JsonSerializer.Deserialize<SavedJob>(row.State, CvJson.Options)
                ?? throw new JsonException("Saved job state is empty.");
            var artifacts = state.StepArtifacts?.ToDictionary(a => a.Step, a => new StepArtifact(a.FileName, a.ContentType, a.Content));
            if (memory.Restore(state.Snapshot, state.Request, row.Pdf, state.ProposedCv, state.ApprovedCv, state.ResultCv, artifacts))
                LogRestored(id.ToString());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogLoadFailed(ex, id.ToString());
        }
    }

    /// <summary>Saves the current state of the job from memory; the lock keeps a later state from being overwritten.</summary>
    private async Task SaveAsync(JobId id)
    {
        await _writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var snapshot = await memory.GetAsync(id).ConfigureAwait(false);
            var request = await memory.GetRequestAsync(id).ConfigureAwait(false);
            var pdf = await memory.GetPdfAsync(id).ConfigureAwait(false);
            if (snapshot is not { Status: JobStatus.Succeeded } || request is null || pdf is null)
                return;

            var artifacts = new List<SavedArtifact>();
            foreach (var step in snapshot.Steps)
            {
                if (await memory.GetStepArtifactAsync(id, step.Name).ConfigureAwait(false) is { } a)
                    artifacts.Add(new SavedArtifact(step.Name, a.FileName, a.ContentType, a.Content));
            }

            var state = new SavedJob(
                snapshot,
                request,
                await memory.GetProposedCvAsync(id).ConfigureAwait(false),
                await memory.GetApprovedCvAsync(id).ConfigureAwait(false),
                await memory.GetResultCvAsync(id).ConfigureAwait(false),
                artifacts);

            await using var connection = await database.OpenAsync(CancellationToken.None).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO finished_jobs (job_id, finished_at, state, pdf)
                VALUES (@jobId, @finishedAt, CAST(@state AS jsonb), @pdf)
                ON CONFLICT (job_id) DO UPDATE
                SET finished_at = EXCLUDED.finished_at, state = EXCLUDED.state, pdf = EXCLUDED.pdf
                """,
                new
                {
                    jobId = id.ToString(),
                    finishedAt = snapshot.FinishedAt ?? timeProvider.GetUtcNow(),
                    state = JsonSerializer.Serialize(state, CvJson.Options),
                    pdf,
                })).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogSaveFailed(ex, id.ToString());
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task DeleteAsync(JobId id)
    {
        await _writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await using var connection = await database.OpenAsync(CancellationToken.None).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM finished_jobs WHERE job_id = @jobId", new { jobId = id.ToString() })).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogSaveFailed(ex, id.ToString());
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private sealed record SavedJob(
        JobSnapshot Snapshot,
        AdaptationRequest Request,
        CvDocument? ProposedCv,
        CvDocument? ApprovedCv,
        CvDocument? ResultCv,
        IReadOnlyList<SavedArtifact>? StepArtifacts);

    private sealed record SavedArtifact(string Step, string FileName, string ContentType, byte[] Content);

    private sealed class Row
    {
        public string State { get; init; } = "";
        public byte[] Pdf { get; init; } = [];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Restored job {JobId} from the database")]
    private partial void LogRestored(string jobId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to load job {JobId} from the database")]
    private partial void LogLoadFailed(Exception ex, string jobId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to save job {JobId} to the database")]
    private partial void LogSaveFailed(Exception ex, string jobId);
}
