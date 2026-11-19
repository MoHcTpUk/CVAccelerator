using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Core.Applications;

/// <summary>A CV sent to an employer, as listed in the history (without the CV and PDF themselves).</summary>
/// <param name="AgentId">Agent of the provider; <c>null</c> for a provider without agents.</param>
/// <param name="AdaptedAt">When the job that produced the CV finished.</param>
/// <param name="SubmittedAt">When the user marked the CV as sent.</param>
/// <param name="Comment">The user's note, or null.</param>
/// <param name="Color">One of <see cref="ApplicationColors.All"/>, or null.</param>
/// <param name="IsFavorite">Favorites are listed first.</param>
/// <param name="IsRejected">The employer turned the application down («Отказано»).</param>
/// <param name="IsAnswered">The employer replied to the application («Ответили»).</param>
/// <param name="IsIgnored">
/// No reply for too long («Проигнорировали»): set by <see cref="IApplicationStore.MarkIgnoredAsync"/>, cleared when the
/// application is marked answered or rejected.
/// </param>
/// <param name="HasPdf">
/// The PDF is saved; <c>false</c> for an application recorded after its job was lost (e.g. the API was restarted)
/// without a PDF from the browser.
/// </param>
/// <param name="HasCv">The final CV JSON is saved; <c>false</c> for an application recorded after its job was lost.</param>
public sealed record ApplicationRecord(
    long Id,
    string JobId,
    string? CompanyName,
    string? VacancyUrl,
    string VacancyText,
    string ProviderId,
    string? AgentId,
    string ModelId,
    DateTimeOffset AdaptedAt,
    DateTimeOffset SubmittedAt,
    string PdfFileName,
    string? Comment = null,
    string? Color = null,
    bool IsFavorite = false,
    bool IsRejected = false,
    bool IsAnswered = false,
    bool IsIgnored = false,
    AtsScoreResult? AtsScore = null,
    bool HasPdf = true,
    bool HasCv = true);

/// <summary>
/// Change of the user's marks on an application: null leaves a field as is, an empty string clears it. Marking the
/// application answered or rejected also clears <see cref="ApplicationRecord.IsIgnored"/>.
/// </summary>
public sealed record ApplicationAnnotationsUpdate(
    string? Comment = null, string? Color = null, bool? IsFavorite = null, bool? IsRejected = null,
    bool? IsAnswered = null);

/// <summary>Colors an application can be marked with (CSS-friendly names).</summary>
public static class ApplicationColors
{
    public static readonly IReadOnlyList<string> All = ["red", "orange", "yellow", "green", "blue", "purple"];
}

/// <summary>
/// Application to record; <see cref="CvJson"/> is the final CV serialized with <c>CvJson.Serialize</c>. Both the CV and
/// the PDF are <c>null</c> when the job was lost and the browser could not send them.
/// </summary>
/// <param name="Comment">The user's note entered before sending, or null.</param>
public sealed record NewApplication(
    string JobId,
    string? CompanyName,
    string? VacancyUrl,
    string VacancyText,
    string ProviderId,
    string? AgentId,
    string ModelId,
    DateTimeOffset AdaptedAt,
    DateTimeOffset SubmittedAt,
    string PdfFileName,
    string? CvJson,
    byte[]? Pdf,
    string? Comment = null,
    AtsScoreResult? AtsScore = null);
