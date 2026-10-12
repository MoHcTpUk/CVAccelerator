using CvAccelerator.Core.Cv;

namespace CvAccelerator.Core.Jobs;

public sealed record AdaptationRequest(string VacancyText, CvDocument BaseCv, string AgentId, string ModelId);
