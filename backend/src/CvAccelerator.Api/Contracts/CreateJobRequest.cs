using System.Text.Json;

namespace CvAccelerator.Api.Contracts;

/// <summary>
/// Body of <c>POST /api/jobs</c>. <see cref="BaseCv"/> is a JSON Resume object or a string containing it;
/// all fields are checked by the endpoint, not by the binder. <see cref="AgentId"/> is left out for a provider without
/// agents. <see cref="Review"/> pauses the job after adaptation
/// until <c>POST /api/jobs/{id}/approve</c> (default: no pause). <see cref="CompanyName"/> and <see cref="VacancyUrl"/>
/// are optional and go to the application history. <see cref="Achievements"/> — the user's optional notes on their
/// achievements and completed tasks, the agent's source material for work highlights; left out, the saved ones are used
/// (<c>PUT /api/profile/achievements</c>). <see cref="ExtraPrompt"/> — the user's optional instructions for this vacancy,
/// appended to the adaptation prompt. <see cref="AllowInvention"/> lets the agent invent achievements, metrics and skills
/// absent from the candidate's data (default: it must not). An empty <see cref="VacancyText"/> makes a PDF of the base CV
/// without adaptation.
/// </summary>
public sealed record CreateJobRequest(
    string? VacancyText,
    JsonElement? BaseCv,
    string? ProviderId,
    string? AgentId,
    string? ModelId,
    bool? Review = null,
    string? CompanyName = null,
    string? VacancyUrl = null,
    string? Achievements = null,
    string? ExtraPrompt = null,
    bool? AllowInvention = null);

public sealed record CreateJobResponse(string JobId);

/// <summary>Body of <c>POST /api/jobs/{id}/approve</c>: the approved CV, a JSON Resume object or a string containing it.</summary>
public sealed record ApproveJobRequest(JsonElement? Cv);

/// <summary>
/// Body of <c>POST /api/jobs/{id}/refine</c>: the CV as the user left it on review and the «Описание правок» an agent
/// applies to it before the job goes back to review.
/// </summary>
public sealed record RefineJobRequest(JsonElement? Cv, string? Instructions);

/// <summary>Base and proposed CVs serialized the same way, so a line diff shows only real changes.</summary>
public sealed record JobReviewDto(string BaseCv, string ProposedCv);
