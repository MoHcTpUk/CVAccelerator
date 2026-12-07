using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Core.Jobs;

/// <param name="ProviderId">LLM provider, e.g. "orca".</param>
/// <param name="AgentId">Agent of the provider; <c>null</c> for a provider without agents.</param>
/// <param name="ReviewRequired">Pause after the "review" step until the user approves the adapted CV.</param>
/// <param name="CompanyName">Company the CV is adapted for, as entered by the user; optional.</param>
/// <param name="VacancyUrl">Where the vacancy came from, free text (usually a URL, may be an email); optional.</param>
/// <param name="ExtraPrompt">
/// The user's additional instructions for this vacancy, appended to the adaptation prompt. Empty when not given.
/// </param>
/// <param name="Invention">
/// What the agent may invent beyond the candidate's data, by category; <c>null</c> forbids everything.
/// </param>
/// <param name="OnePage">
/// The CV must fit one A4 page: the agent's prompts get the page limit and the PDF layout is densified until it fits.
/// <c>false</c> — no limit, the PDF is compiled once with the standard layout and may have several pages.
/// </param>
/// <param name="Compress">
/// With <paramref name="OnePage"/>: shorten a CV longer than the limit of visible characters with the LLM (the "compress"
/// step and after a refinement). <c>false</c> — the CV goes on as the agent wrote it; the PDF layout fit still applies.
/// </param>
/// <param name="SelectSkills">
/// Pause after the "extract-keywords" step until the user chooses which vacancy skills to claim
/// (<see cref="SkillSelection"/>). <c>false</c> — no pause, the terms are only a hint for the ATS score.
/// </param>
/// <param name="PresetSkills">
/// The vacancy terms and the skill choice taken from an earlier job of this vacancy: the "extract-keywords" step uses
/// them instead of calling the LLM and does not pause, whatever <paramref name="SelectSkills"/> is. <c>null</c> — the
/// terms are extracted.
/// </param>
public sealed record AdaptationRequest(
    string VacancyText,
    CvDocument BaseCv,
    string ProviderId,
    string? AgentId,
    string ModelId,
    bool ReviewRequired = false,
    string? CompanyName = null,
    string? VacancyUrl = null,
    string ExtraPrompt = "",
    InventionPolicy? Invention = null,
    bool OnePage = true,
    bool SelectSkills = false,
    PresetSkills? PresetSkills = null,
    bool Compress = true);

/// <summary>
/// The vacancy terms and the user's choice among them, given when the job is created (a regeneration with an edited
/// choice). <see cref="Keywords"/> are sanitized (<see cref="JobKeywords.Sanitized"/>).
/// </summary>
public sealed record PresetSkills(JobKeywords Keywords, SkillSelection Selection);

/// <summary>Categories of content the agent may invent when they are absent from the candidate's data.</summary>
public sealed record InventionPolicy(bool Skills = false, bool Metrics = false, bool Achievements = false)
{
    public static InventionPolicy None { get; } = new();
}
