using System.Collections.Concurrent;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>
/// In-process job store. Finished jobs expire <see cref="JobsOptions.Ttl"/> after <c>FinishedAt</c>, jobs awaiting
/// review or a skill choice — after <c>PausedAt</c>; expired jobs are invisible immediately and removed by <see cref="EvictExpired"/>.
/// </summary>
public sealed class InMemoryJobStore(IOptions<JobsOptions> options, TimeProvider timeProvider) : IJobStore
{
    private readonly ConcurrentDictionary<JobId, Entry> _entries = new();

    public Task CreateAsync(JobSnapshot snapshot, AdaptationRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(request);

        if (!_entries.TryAdd(snapshot.Id, new Entry(snapshot, request)))
            throw new InvalidOperationException($"Job {snapshot.Id} already exists.");

        return Task.CompletedTask;
    }

    public Task<JobSnapshot?> GetAsync(JobId id, CancellationToken ct = default) =>
        Task.FromResult(TryGetLive(id)?.Snapshot);

    public Task<AdaptationRequest?> GetRequestAsync(JobId id, CancellationToken ct = default) =>
        Task.FromResult(TryGetLive(id)?.Request);

    public Task<JobSnapshot> UpdateAsync(JobId id, Func<JobSnapshot, JobSnapshot> update, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        var entry = TryGetLive(id) ?? throw new KeyNotFoundException($"Job {id} not found.");
        lock (entry)
        {
            var updated = update(entry.Snapshot)
                ?? throw new InvalidOperationException("Job update returned null.");
            if (updated.Id != id)
                throw new InvalidOperationException("Job update must not change the job id.");

            entry.Snapshot = updated;
            return Task.FromResult(updated);
        }
    }

    public Task SavePdfAsync(JobId id, byte[] pdf, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        var entry = TryGetLive(id) ?? throw new KeyNotFoundException($"Job {id} not found.");
        entry.Pdf = pdf;
        return Task.CompletedTask;
    }

    public Task<byte[]?> GetPdfAsync(JobId id, CancellationToken ct = default) =>
        Task.FromResult(TryGetLive(id)?.Pdf);

    public Task SaveProposedCvAsync(JobId id, CvDocument cv, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cv);
        GetLive(id).ProposedCv = cv;
        return Task.CompletedTask;
    }

    public Task<CvDocument?> GetProposedCvAsync(JobId id, CancellationToken ct = default) =>
        Task.FromResult(TryGetLive(id)?.ProposedCv);

    public Task SaveApprovedCvAsync(JobId id, CvDocument cv, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cv);
        GetLive(id).ApprovedCv = cv;
        return Task.CompletedTask;
    }

    public Task<CvDocument?> GetApprovedCvAsync(JobId id, CancellationToken ct = default) =>
        Task.FromResult(TryGetLive(id)?.ApprovedCv);

    public Task SaveResultCvAsync(JobId id, CvDocument cv, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cv);
        GetLive(id).ResultCv = cv;
        return Task.CompletedTask;
    }

    public Task<CvDocument?> GetResultCvAsync(JobId id, CancellationToken ct = default) =>
        Task.FromResult(TryGetLive(id)?.ResultCv);

    public Task SaveStepArtifactAsync(JobId id, string step, StepArtifact artifact, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(step);
        ArgumentNullException.ThrowIfNull(artifact);
        GetLive(id).StepArtifacts[step] = artifact;
        return Task.CompletedTask;
    }

    public Task<StepArtifact?> GetStepArtifactAsync(JobId id, string step, CancellationToken ct = default) =>
        Task.FromResult(TryGetLive(id)?.StepArtifacts.GetValueOrDefault(step));

    /// <summary>
    /// Puts back a job saved before a restart (<see cref="PersistentJobStore"/>); a job already in memory is kept.
    /// Returns <c>false</c> when the restored job is already expired.
    /// </summary>
    public bool Restore(
        JobSnapshot snapshot,
        AdaptationRequest request,
        byte[]? pdf,
        CvDocument? proposedCv,
        CvDocument? approvedCv,
        CvDocument? resultCv,
        IReadOnlyDictionary<string, StepArtifact>? stepArtifacts)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(request);

        if (IsExpired(snapshot, timeProvider.GetUtcNow()))
            return false;

        var entry = new Entry(snapshot, request) { Pdf = pdf, ProposedCv = proposedCv, ApprovedCv = approvedCv, ResultCv = resultCv };
        foreach (var (step, artifact) in stepArtifacts ?? new Dictionary<string, StepArtifact>())
            entry.StepArtifacts[step] = artifact;
        _entries.TryAdd(snapshot.Id, entry);
        return true;
    }

    /// <summary>Removes finished jobs whose TTL has elapsed. Returns the number of removed jobs.</summary>
    public int EvictExpired()
    {
        var now = timeProvider.GetUtcNow();
        var evicted = 0;

        foreach (var (id, entry) in _entries)
        {
            if (IsExpired(entry.Snapshot, now) && _entries.TryRemove(new KeyValuePair<JobId, Entry>(id, entry)))
                evicted++;
        }

        return evicted;
    }

    private Entry GetLive(JobId id) => TryGetLive(id) ?? throw new KeyNotFoundException($"Job {id} not found.");

    private Entry? TryGetLive(JobId id) =>
        _entries.TryGetValue(id, out var entry) && !IsExpired(entry.Snapshot, timeProvider.GetUtcNow())
            ? entry
            : null;

    private bool IsExpired(JobSnapshot snapshot, DateTimeOffset now)
    {
        var since = snapshot.Status switch
        {
            JobStatus.Succeeded or JobStatus.Failed or JobStatus.Cancelled => snapshot.FinishedAt,
            JobStatus.AwaitingReview or JobStatus.AwaitingSkills => snapshot.PausedAt,
            _ => null,
        };
        return since is { } start && now - start > options.Value.Ttl;
    }

    private sealed class Entry(JobSnapshot snapshot, AdaptationRequest request)
    {
        public volatile JobSnapshot Snapshot = snapshot;
        public volatile byte[]? Pdf;
        public volatile CvDocument? ProposedCv;
        public volatile CvDocument? ApprovedCv;
        public volatile CvDocument? ResultCv;

        public AdaptationRequest Request { get; } = request;

        public ConcurrentDictionary<string, StepArtifact> StepArtifacts { get; } = new(StringComparer.Ordinal);
    }
}
