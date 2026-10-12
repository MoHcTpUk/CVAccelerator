using CvAccelerator.Core.Cv;

namespace CvAccelerator.Core.Jobs;

/// <param name="ReviewRequired">Pause after the "review" step until the user approves the adapted CV.</param>
public sealed record AdaptationRequest(
    string VacancyText,
    CvDocument BaseCv,
    string AgentId,
    string ModelId,
    bool ReviewRequired = false);
