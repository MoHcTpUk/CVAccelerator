using CvAccelerator.Core.Cv;

namespace CvAccelerator.Core.Jobs;

/// <param name="ProviderId">LLM provider, e.g. "orca".</param>
/// <param name="AgentId">Agent of the provider; <c>null</c> for a provider without agents.</param>
/// <param name="ReviewRequired">Pause after the "review" step until the user approves the adapted CV.</param>
/// <param name="CompanyName">Company the CV is adapted for, as entered by the user; optional.</param>
/// <param name="VacancyUrl">Where the vacancy came from, free text (usually a URL, may be an email); optional.</param>
/// <param name="Achievements">
/// The user's notes on their achievements and completed tasks, free text; the agent's source material for work
/// highlights. Empty when not given.
/// </param>
/// <param name="ExtraPrompt">
/// The user's additional instructions for this vacancy, appended to the adaptation prompt. Empty when not given.
/// </param>
/// <param name="Invention">
/// What the agent may invent beyond the candidate's data, by category; <c>null</c> forbids everything.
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
    string Achievements = "",
    string ExtraPrompt = "",
    InventionPolicy? Invention = null);

/// <summary>Categories of content the agent may invent when they are absent from the candidate's data.</summary>
public sealed record InventionPolicy(bool Skills = false, bool Metrics = false, bool Achievements = false)
{
    public static InventionPolicy None { get; } = new();
}
