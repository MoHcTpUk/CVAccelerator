using CvAccelerator.Core.Cv;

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

    /// <summary>CV produced before the review pause, shown to the user.</summary>
    Task SaveProposedCvAsync(JobId id, CvDocument cv, CancellationToken ct = default);

    Task<CvDocument?> GetProposedCvAsync(JobId id, CancellationToken ct = default);

    /// <summary>CV approved (and possibly edited) by the user; the pipeline resumes with it.</summary>
    Task SaveApprovedCvAsync(JobId id, CvDocument cv, CancellationToken ct = default);

    Task<CvDocument?> GetApprovedCvAsync(JobId id, CancellationToken ct = default);

    /// <summary>Final CV the PDF was built from (after review and edits).</summary>
    Task SaveResultCvAsync(JobId id, CvDocument cv, CancellationToken ct = default);

    Task<CvDocument?> GetResultCvAsync(JobId id, CancellationToken ct = default);

    /// <summary>Result of a succeeded step; replaces an earlier one of the same step.</summary>
    Task SaveStepArtifactAsync(JobId id, string step, StepArtifact artifact, CancellationToken ct = default);

    Task<StepArtifact?> GetStepArtifactAsync(JobId id, string step, CancellationToken ct = default);
}
