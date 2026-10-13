using CvAccelerator.Api.Endpoints;
using CvAccelerator.Core.Applications;

namespace CvAccelerator.Api.Contracts;

/// <summary>Body of <c>POST /api/applications</c>: the succeeded job whose CV was sent.</summary>
public sealed record CreateApplicationRequest(string? JobId);

public sealed record CreateApplicationResponse(long Id);

/// <summary>An application in the history. <see cref="VacancyText"/> is set only for a single application.</summary>
public sealed record ApplicationDto(
    long Id,
    string JobId,
    string? CompanyName,
    string? VacancyUrl,
    string AgentId,
    string ModelId,
    DateTime AdaptedAt,
    DateTime SubmittedAt,
    string PdfFileName,
    string PdfUrl,
    string CvUrl,
    string? VacancyText)
{
    public static ApplicationDto From(ApplicationRecord record, bool withVacancyText = false) => new(
        record.Id,
        record.JobId,
        record.CompanyName,
        record.VacancyUrl,
        record.AgentId,
        record.ModelId,
        record.AdaptedAt.UtcDateTime,
        record.SubmittedAt.UtcDateTime,
        record.PdfFileName,
        ApplicationsEndpoints.PdfPath(record.Id),
        ApplicationsEndpoints.CvPath(record.Id),
        withVacancyText ? record.VacancyText : null);
}
