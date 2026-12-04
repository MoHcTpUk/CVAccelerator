using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Core.Jobs;

/// <summary>
/// The refined (and, for a one-page job, compressed) CV and the report of the changes (<c>null</c> if there is none).
/// <paramref name="SkillViolations"/> — unselected skills left in its text; <c>null</c> without a skill choice.
/// </summary>
public sealed record CvRefinement(CvDocument Cv, string? Summary, IReadOnlyList<SkillViolation>? SkillViolations = null);

/// <summary>
/// Refines the CV the user left on review by an LLM agent, according to the user's «Описание правок». A one-page job's
/// result longer than the limit of visible characters is compressed before it is returned.
/// </summary>
public interface ICvRefiner
{
    /// <param name="keywords">The vacancy terms saved with the job: the required ones survive the compression; <c>null</c> when unknown.</param>
    /// <param name="selection">The user's choice of vacancy skills: the result is checked against it; <c>null</c> without one.</param>
    /// <param name="workDir">Job working directory: the debug files of the refinement go there.</param>
    /// <param name="correlationId">Job id: used in logs and the provider's folder names.</param>
    /// <param name="progress">Intermediate statuses for the UI (Russian).</param>
    Task<CvRefinement> RefineAsync(
        AdaptationRequest request,
        CvDocument currentCv,
        string instructions,
        JobKeywords? keywords,
        SkillSelection? selection,
        DirectoryInfo workDir,
        string correlationId,
        IProgress<string>? progress,
        CancellationToken cancellationToken);
}
