using System.Text.Json;

namespace CvAccelerator.Api.Contracts;

/// <summary>
/// Body of <c>POST /api/jobs</c>. <see cref="BaseCv"/> is a JSON Resume object or a string containing it;
/// all fields are checked by the endpoint, not by the binder.
/// </summary>
public sealed record CreateJobRequest(string? VacancyText, JsonElement? BaseCv, string? AgentId, string? ModelId);

public sealed record CreateJobResponse(string JobId);
