using System.Text.Json;
using CvAccelerator.Core.Jobs;

namespace CvAccelerator.Api.Contracts;

/// <summary>
/// Body of <c>POST /api/jobs</c>. <see cref="BaseCv"/> is a JSON Resume object or a string containing it;
/// all fields are checked by the endpoint, not by the binder. <see cref="AgentId"/> is left out for a provider without
/// agents. <see cref="Review"/> pauses the job after adaptation
/// until <c>POST /api/jobs/{id}/approve</c> (default: no pause). <see cref="CompanyName"/> and <see cref="VacancyUrl"/>
/// are optional and go to the application history. <see cref="ExtraPrompt"/> — the user's optional instructions for this vacancy,
/// appended to the adaptation prompt. <see cref="Invention"/> lets the agent invent skills, metrics and achievements
/// absent from the candidate's data, per category (default: nothing). <see cref="OnePage"/> — the CV must fit one A4
/// page (default: yes); <c>false</c> drops the page limit from the agent's prompts and lets the PDF have several pages.
/// <see cref="Compress"/> — shorten a one-page CV longer than the character limit with the LLM (default: yes).
/// <see cref="SelectSkills"/> pauses the job after the vacancy skills are extracted until
/// <c>POST /api/jobs/{id}/skills</c> (default: no pause). <see cref="Skills"/> — the terms of an earlier job and an
/// edited choice among them: the job uses them instead of extracting the terms and does not pause for a choice.
/// An empty <see cref="VacancyText"/> makes a PDF of
/// the base CV without adaptation.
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
    string? ExtraPrompt = null,
    InventionPolicy? Invention = null,
    bool? OnePage = null,
    bool? SelectSkills = null,
    PresetSkillsRequest? Skills = null,
    bool? Compress = null);

/// <summary>
/// <see cref="CreateJobRequest.Skills"/>: the vacancy terms as an earlier job returned them (<see cref="JobKeywordsDto"/>)
/// and the choice among them, as in <see cref="SelectSkillsRequest"/>.
/// </summary>
public sealed record PresetSkillsRequest(
    PresetKeywordsRequest? Keywords,
    IReadOnlyList<string>? Selected,
    IReadOnlyList<string>? Excluded = null);

/// <summary>
/// The vacancy terms of <see cref="PresetSkillsRequest"/>, in the naming of <see cref="JobKeywordsDto"/>. <c>inCv</c> is
/// optional: the marks carry over to the new job; marks for other terms are dropped.
/// </summary>
public sealed record PresetKeywordsRequest(
    string? Role,
    IReadOnlyList<string>? RequiredSkills,
    IReadOnlyList<string>? PreferredSkills,
    IReadOnlyList<string>? Keywords,
    IReadOnlyList<SkillInCvDto?>? InCv = null);

public sealed record CreateJobResponse(string JobId);

/// <summary>
/// Body of <c>POST /api/jobs/{id}/skills</c>: the vacancy skills the user selected and the ones they excluded (must not be
/// in the CV at all), out of the extracted ones (case-insensitive); the others are unselected. <c>excluded</c> is optional.
/// </summary>
public sealed record SelectSkillsRequest(IReadOnlyList<string>? Selected, IReadOnlyList<string>? Excluded = null);

/// <summary>Body of <c>POST /api/jobs/{id}/approve</c>: the approved CV, a JSON Resume object or a string containing it.</summary>
public sealed record ApproveJobRequest(JsonElement? Cv);

/// <summary>
/// Body of <c>POST /api/jobs/{id}/refine</c>: the CV as the user left it on review and the «Описание правок» an agent
/// applies to it before the job goes back to review.
/// </summary>
public sealed record RefineJobRequest(JsonElement? Cv, string? Instructions);

/// <summary>Base and proposed CVs serialized the same way, so a line diff shows only real changes.</summary>
public sealed record JobReviewDto(string BaseCv, string ProposedCv);
