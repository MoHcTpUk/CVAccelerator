namespace CvAccelerator.Core.Jobs;

public interface IJobStore
{
    Task CreateAsync(JobSnapshot snapshot, AdaptationRequest request, CancellationToken ct = default);

    Task<JobSnapshot?> GetAsync(JobId id, CancellationToken ct = default);

    Task<AdaptationRequest?> GetRequestAsync(JobId id, CancellationToken ct = default);

    /// <summary>Atomically replaces the snapshot with <paramref name="update"/>(current).</summary>
    /// <exception cref="KeyNotFoundException">The job does not exist.</exception>
    Task<JobSnapshot> UpdateAsync(JobId id, Func<JobSnapshot, JobSnapshot> update, CancellationToken ct = default);

    Task SavePdfAsync(JobId id, byte[] pdf, CancellationToken ct = default);

    Task<byte[]?> GetPdfAsync(JobId id, CancellationToken ct = default);
}
