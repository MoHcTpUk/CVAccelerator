namespace CvAccelerator.Core.Applications;

/// <summary>Durable history of sent CVs. Any number of applications per company or vacancy; one per job.</summary>
public interface IApplicationStore
{
    /// <summary>Creates the storage if it does not exist yet.</summary>
    Task InitializeAsync(CancellationToken ct = default);

    /// <returns>Id of the new application.</returns>
    /// <exception cref="DuplicateApplicationException">The job is already recorded.</exception>
    Task<long> AddAsync(NewApplication application, CancellationToken ct = default);

    /// <summary>All applications: favorites first, then the most recently submitted first.</summary>
    Task<IReadOnlyList<ApplicationRecord>> ListAsync(CancellationToken ct = default);

    Task<ApplicationRecord?> GetAsync(long id, CancellationToken ct = default);

    Task<long?> FindByJobAsync(string jobId, CancellationToken ct = default);

    Task<byte[]?> GetPdfAsync(long id, CancellationToken ct = default);

    Task<string?> GetCvJsonAsync(long id, CancellationToken ct = default);

    /// <summary>Changes the comment, color, favorite, rejection and answer marks (see <see cref="ApplicationAnnotationsUpdate"/>).</summary>
    /// <returns>The updated application, or null if there is no such application.</returns>
    Task<ApplicationRecord?> UpdateAnnotationsAsync(long id, ApplicationAnnotationsUpdate update, CancellationToken ct = default);

    /// <summary>Replaces the PDF and its file name (a CV uploaded by the user into the history).</summary>
    /// <returns>The updated application, or null if there is no such application.</returns>
    Task<ApplicationRecord?> ReplacePdfAsync(long id, byte[] pdf, string pdfFileName, CancellationToken ct = default);

    /// <summary>Replaces the final CV JSON (serialized with <c>CvJson.Serialize</c>).</summary>
    /// <returns>The updated application, or null if there is no such application.</returns>
    Task<ApplicationRecord?> ReplaceCvJsonAsync(long id, string cvJson, CancellationToken ct = default);

    /// <summary>
    /// Marks as ignored («Проигнорировали») the applications submitted before <paramref name="submittedBefore"/> that are
    /// neither answered nor rejected.
    /// </summary>
    /// <returns>How many applications were marked now (already ignored ones are not counted).</returns>
    Task<int> MarkIgnoredAsync(DateTimeOffset submittedBefore, CancellationToken ct = default);

    /// <returns>False if there is no such application.</returns>
    Task<bool> DeleteAsync(long id, CancellationToken ct = default);
}

public sealed class DuplicateApplicationException(string jobId, Exception? innerException = null)
    : Exception($"Job {jobId} is already recorded as an application.", innerException)
{
    public string JobId { get; } = jobId;
}
