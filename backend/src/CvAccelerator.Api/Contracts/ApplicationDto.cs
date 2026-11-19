using CvAccelerator.Api.Endpoints;
using CvAccelerator.Core.Applications;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Api.Contracts;

/// <summary>
/// Body of <c>POST /api/applications</c>: the succeeded job whose CV was sent and an optional comment.
/// <see cref="Fallback"/> is what the browser knows of the job; it is recorded instead when the job is gone from the
/// server (expired or lost on a restart).
/// </summary>
public sealed record CreateApplicationRequest(string? JobId, string? Comment = null, ApplicationFallback? Fallback = null);

/// <summary>The job as the browser saw it; <see cref="PdfBase64"/> is the PDF it downloaded, if any.</summary>
public sealed record ApplicationFallback(
    string? CompanyName,
    string? VacancyUrl,
    string? VacancyText,
    string? ProviderId,
    string? AgentId,
    string? ModelId,
    DateTimeOffset? AdaptedAt,
    string? PdfFileName,
    string? PdfBase64,
    AtsScoreResult? AtsScore);

public sealed record CreateApplicationResponse(long Id);

/// <summary>
/// Body of <c>PATCH /api/applications/{id}</c>: an omitted (null) field is left as is; an empty string clears the comment
/// or the color.
/// </summary>
public sealed record UpdateApplicationRequest(string? Comment, string? Color, bool? IsFavorite, bool? IsRejected, bool? IsAnswered);

/// <summary>
/// An application in the history. <see cref="VacancyText"/> is set only for a single application. <see cref="IsIgnored"/>
/// («Проигнорировали») is set by the server, not by <see cref="UpdateApplicationRequest"/>.
/// </summary>
public sealed record ApplicationDto(
    long Id,
    string JobId,
    string? CompanyName,
    string? VacancyUrl,
    string ProviderId,
    string? AgentId,
    string ModelId,
    DateTime AdaptedAt,
    DateTime SubmittedAt,
    string PdfFileName,
    string? PdfUrl,
    string? CvUrl,
    string? VacancyText,
    string? Comment,
    string? Color,
    bool IsFavorite,
    bool IsRejected,
    bool IsAnswered,
    bool IsIgnored,
    AtsScoreResult? AtsScore)
{
    public static ApplicationDto From(ApplicationRecord record, bool withVacancyText = false) => new(
        record.Id,
        record.JobId,
        record.CompanyName,
        record.VacancyUrl,
        record.ProviderId,
        record.AgentId,
        record.ModelId,
        record.AdaptedAt.UtcDateTime,
        record.SubmittedAt.UtcDateTime,
        record.PdfFileName,
        record.HasPdf ? ApplicationsEndpoints.PdfPath(record.Id) : null,
        record.HasCv ? ApplicationsEndpoints.CvPath(record.Id) : null,
        withVacancyText ? record.VacancyText : null,
        record.Comment,
        record.Color,
        record.IsFavorite,
        record.IsRejected,
        record.IsAnswered,
        record.IsIgnored,
        record.AtsScore);
}
