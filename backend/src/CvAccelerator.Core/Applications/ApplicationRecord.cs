namespace CvAccelerator.Core.Applications;

/// <summary>A CV sent to an employer, as listed in the history (without the CV and PDF themselves).</summary>
/// <param name="AdaptedAt">When the job that produced the CV finished.</param>
/// <param name="SubmittedAt">When the user marked the CV as sent.</param>
public sealed record ApplicationRecord(
    long Id,
    string JobId,
    string? CompanyName,
    string? VacancyUrl,
    string VacancyText,
    string AgentId,
    string ModelId,
    DateTimeOffset AdaptedAt,
    DateTimeOffset SubmittedAt,
    string PdfFileName);

/// <summary>Application to record; <see cref="CvJson"/> is the final CV serialized with <c>CvJson.Serialize</c>.</summary>
public sealed record NewApplication(
    string JobId,
    string? CompanyName,
    string? VacancyUrl,
    string VacancyText,
    string AgentId,
    string ModelId,
    DateTimeOffset AdaptedAt,
    DateTimeOffset SubmittedAt,
    string PdfFileName,
    string CvJson,
    byte[] Pdf);
