using CvAccelerator.Core.Jobs;
using CvAccelerator.Api.Endpoints;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Api.Contracts;

public sealed record JobStepDto(
    string Name,
    JobStepStatus Status,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    string? Message,
    string? ArtifactUrl,
    string? ArtifactFileName,
    string? Summary);

public sealed record JobErrorDto(string Step, string Message, string? Details);

/// <summary>
/// The vacancy terms extracted for the job (<see cref="JobKeywords"/>), in the API's naming. <see cref="InCv"/> — the terms
/// the base CV already has, with the CV text they were found by (<see cref="JobKeywords.InCv"/>); empty without marks.
/// </summary>
public sealed record JobKeywordsDto(
    string? Role,
    IReadOnlyList<string> RequiredSkills,
    IReadOnlyList<string> PreferredSkills,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<SkillInCvDto> InCv)
{
    public static JobKeywordsDto From(JobKeywords keywords) => new(
        keywords.Role,
        keywords.RequiredSkills ?? [],
        keywords.PreferredSkills ?? [],
        keywords.Keywords ?? [],
        [.. (keywords.InCv ?? []).Select(m => new SkillInCvDto(m.Term, m.Evidence))]);
}

/// <summary>An extracted term the base CV already has (<see cref="SkillInCv"/>).</summary>
public sealed record SkillInCvDto(string Term, string Evidence);

/// <summary>The user's choice of vacancy skills (<see cref="SkillSelection"/>).</summary>
public sealed record SkillSelectionDto(
    IReadOnlyList<string> Selected,
    IReadOnlyList<string> Unselected,
    bool UnselectedAllowed,
    IReadOnlyList<string> Excluded);

/// <summary>An unselected skill left in the CV: the term and the JSON path of the field (<c>work[0].highlights[1]</c>).</summary>
public sealed record SkillViolationDto(string Term, string Path);

/// <summary>
/// Job status for the UI. <see cref="PdfUrl"/> and <see cref="FileName"/> are set only when succeeded,
/// <see cref="ReviewUrl"/> only when the CV can be checked (<see cref="JobsEndpoints.CanReview"/>), <see cref="ApplicationId"/> once the CV is marked as sent,
/// <see cref="RefinementPrompt"/> while an agent refines the CV by the user's «Описание правок».
/// <see cref="CvLength"/> — visible characters of the CV on review (then of the approved one), <see cref="CvLengthLimit"/>
/// — the one-page limit; both <c>null</c> for jobs saved before they existed, the limit also without the one-page limit.
/// <see cref="JobKeywords"/> — the extracted vacancy terms (what the user chooses from in
/// <see cref="JobStatus.AwaitingSkills"/>); <see cref="SkillSelection"/> — the user's choice; <see cref="SkillViolations"/>
/// — unselected skills left in the CV; all <c>null</c> when absent.
/// </summary>
public sealed record JobDto(
    string Id,
    JobStatus Status,
    string ProviderId,
    string? AgentId,
    string ModelId,
    string? CompanyName,
    string? VacancyUrl,
    bool OnePage,
    InventionPolicy Invention,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    string? CurrentStep,
    IReadOnlyList<JobStepDto> Steps,
    JobErrorDto? Error,
    string? PdfUrl,
    string? FileName,
    string? ReviewUrl,
    long? ApplicationId,
    string? RefinementPrompt,
    AtsScoreResult? AtsScore,
    int? CvLength,
    int? CvLengthLimit,
    JobKeywordsDto? JobKeywords,
    SkillSelectionDto? SkillSelection,
    IReadOnlyList<SkillViolationDto>? SkillViolations)
{
    public static JobDto From(JobSnapshot job)
    {
        var succeeded = job.Status == JobStatus.Succeeded;
        return new JobDto(
            job.Id.ToString(),
            job.Status,
            job.ProviderId,
            job.AgentId,
            job.ModelId,
            job.CompanyName,
            job.VacancyUrl,
            job.OnePage,
            job.Invention ?? InventionPolicy.None,
            job.CreatedAt.UtcDateTime,
            job.StartedAt?.UtcDateTime,
            job.FinishedAt?.UtcDateTime,
            job.CurrentStep,
            [.. job.Steps.Select(s => new JobStepDto(
                s.Name,
                s.Status,
                s.StartedAt?.UtcDateTime,
                s.FinishedAt?.UtcDateTime,
                s.Message,
                s.ArtifactFileName is null ? null : JobsEndpoints.StepArtifactPath(job.Id, s.Name),
                s.ArtifactFileName,
                s.Summary))],
            job.Error is { } error ? From(error) : null,
            succeeded ? JobsEndpoints.PdfPath(job.Id) : null,
            succeeded ? job.PdfFileName : null,
            JobsEndpoints.CanReview(job) ? JobsEndpoints.ReviewPath(job.Id) : null,
            job.ApplicationId,
            job.RefinementPrompt,
            job.AtsScore,
            job.CvLength,
            job.CvLengthLimit,
            job.JobKeywords is { } keywords ? JobKeywordsDto.From(keywords) : null,
            job.SkillSelection is { } selection
                ? new SkillSelectionDto(selection.Selected, selection.Unselected, selection.UnselectedAllowed, selection.Excluded)
                : null,
            job.SkillViolations is { } violations ? [.. violations.Select(v => new SkillViolationDto(v.Term, v.Path))] : null);
    }

    private static JobErrorDto From(PipelineError error) => new(error.Step, error.Message, error.Details);
}
