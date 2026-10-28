using CvAccelerator.Core.Cv;

namespace CvAccelerator.Core.Jobs;

/// <summary>The refined CV and the agent's report of the changes (<c>null</c> if it gave none).</summary>
public sealed record CvRefinement(CvDocument Cv, string? Summary);

/// <summary>Refines the CV the user left on review by an LLM agent, according to the user's «Описание правок».</summary>
public interface ICvRefiner
{
    /// <param name="workDir">Job working directory: the debug files of the refinement go there.</param>
    /// <param name="correlationId">Job id: used in logs and the provider's folder names.</param>
    /// <param name="progress">Intermediate statuses for the UI (Russian).</param>
    Task<CvRefinement> RefineAsync(
        AdaptationRequest request,
        CvDocument currentCv,
        string instructions,
        DirectoryInfo workDir,
        string correlationId,
        IProgress<string>? progress,
        CancellationToken cancellationToken);
}
