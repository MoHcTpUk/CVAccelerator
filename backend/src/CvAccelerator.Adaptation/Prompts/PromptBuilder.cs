using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;

namespace CvAccelerator.Adaptation.Prompts;

/// <summary>Prompt text, input files for the model, the output file name and the prompt version.</summary>
public sealed record AdaptationPrompt(
    string Text,
    IReadOnlyList<LlmAttachment> Attachments,
    string OutputFileName,
    string? SummaryFileName,
    string Version);

/// <summary>
/// Builds the "adapt-cv" and "refine-cv" prompts from their current texts in <see cref="PromptLibrary"/> (the user's
/// edit or the embedded templates <c>Prompts/*.md</c>). The text starts with the version line, so the debug prompt.md
/// shows it.
/// </summary>
public sealed class PromptBuilder(PromptLibrary library)
{
    public const string VacancyFileName = "vacancy.txt";
    public const string BaseCvFileName = "base-cv.json";
    public const string AchievementsFileName = "achievements.md";
    public const string CurrentCvFileName = "current-cv.json";
    public const string InstructionsFileName = "instructions.txt";
    public const string OutputFileName = "adapted-cv.json";
    public const string RefinedCvFileName = "refined-cv.json";
    public const string JobKeywordsFileName = "job-keywords.json";
    public const string SummaryFileName = "summary.md";
    public const string ExtraPromptHeading = "Additional instructions from the user (follow them; they take precedence over the rules above, except the output rules)";

    public async Task<AdaptationPrompt> BuildAsync(AdaptationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var prompt = await library.GetAsync(library.AdaptCv, ct).ConfigureAwait(false);
        var text = ApplyPlaceholders(prompt);
        // Appended after the main prompt, so it works with the user's edit of the template too.
        if (!string.IsNullOrWhiteSpace(request.ExtraPrompt))
            text += $"\n\n## {ExtraPromptHeading}\n{request.ExtraPrompt.Trim()}\n";

        // The achievements file is attached even when empty: the prompt refers to it.
        LlmAttachment[] attachments =
        [
            new(VacancyFileName, request.VacancyText),
            new(BaseCvFileName, CvJson.Serialize(request.BaseCv)),
            new(AchievementsFileName, request.Achievements),
        ];

        return new AdaptationPrompt(text, attachments, OutputFileName, SummaryFileName, prompt.Version);
    }

    /// <summary>
    /// The "refine-cv" prompt: the already adapted (and possibly hand-edited) CV plus the user's instructions and
    /// achievements.
    /// </summary>
    public async Task<AdaptationPrompt> BuildRefineAsync(
        string vacancyText,
        CvDocument currentCv,
        string instructions,
        string achievements,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(currentCv);
        ArgumentNullException.ThrowIfNull(instructions);
        ArgumentNullException.ThrowIfNull(achievements);

        var prompt = await library.GetAsync(library.RefineCv, ct).ConfigureAwait(false);
        var text = ApplyPlaceholders(prompt);

        LlmAttachment[] attachments =
        [
            new(VacancyFileName, vacancyText),
            new(CurrentCvFileName, CvJson.Serialize(currentCv)),
            new(InstructionsFileName, instructions),
            new(AchievementsFileName, achievements),
        ];

        return new AdaptationPrompt(text, attachments, RefinedCvFileName, SummaryFileName, prompt.Version);
    }

    /// <summary>The "extract-job-keywords" prompt: vacancy requirements for the ATS score, no report.</summary>
    public async Task<AdaptationPrompt> BuildExtractKeywordsAsync(string vacancyText, CancellationToken ct)
    {
        var prompt = await library.GetAsync(library.ExtractJobKeywords, ct).ConfigureAwait(false);
        return new AdaptationPrompt(
            ApplyPlaceholders(prompt), [new(VacancyFileName, vacancyText)], JobKeywordsFileName, null, prompt.Version);
    }

    private static string ApplyPlaceholders(PromptState prompt) =>
        prompt.Definition.Placeholders.Aggregate(
            $"<!-- prompt: {prompt.Version} -->\n{prompt.Text}",
            (current, placeholder) => current.Replace(placeholder.Name, placeholder.Value, StringComparison.Ordinal));
}
