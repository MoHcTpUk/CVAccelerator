using CvAccelerator.Core.Cv;

namespace CvAccelerator.Core.Jobs;

/// <param name="ReviewRequired">Pause after the "review" step until the user approves the adapted CV.</param>
/// <param name="CompanyName">Company the CV is adapted for, as entered by the user; optional.</param>
/// <param name="VacancyUrl">Where the vacancy came from, free text (usually a URL, may be an email); optional.</param>
public sealed record AdaptationRequest(
    string VacancyText,
    CvDocument BaseCv,
    string AgentId,
    string ModelId,
    bool ReviewRequired = false,
    string? CompanyName = null,
    string? VacancyUrl = null);
