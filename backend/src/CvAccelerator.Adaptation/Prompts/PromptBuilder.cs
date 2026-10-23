using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;

namespace CvAccelerator.Adaptation.Prompts;

/// <summary>Prompt text, input files for the model, the output file name and the prompt version.</summary>
public sealed record AdaptationPrompt(
    string Text,
    IReadOnlyList<LlmAttachment> Attachments,
    string OutputFileName,
    string SummaryFileName,
    string Version);

/// <summary>
/// Builds the "adapt-cv" prompt from its current text in <see cref="PromptLibrary"/> (the user's edit or the embedded
/// template <c>Prompts/adapt-cv.md</c>). The text starts with the version line, so the debug prompt.md shows it.
/// </summary>
public sealed class PromptBuilder(PromptLibrary library)
{
    public const string VacancyFileName = "vacancy.txt";
    public const string BaseCvFileName = "base-cv.json";
    public const string OutputFileName = "adapted-cv.json";
    public const string SummaryFileName = "summary.md";

    public async Task<AdaptationPrompt> BuildAsync(AdaptationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var prompt = await library.GetAsync(library.AdaptCv, ct).ConfigureAwait(false);
        var text = prompt.Definition.Placeholders.Aggregate(
            $"<!-- prompt: {prompt.Version} -->\n{prompt.Text}",
            (current, placeholder) => current.Replace(placeholder.Name, placeholder.Value, StringComparison.Ordinal));

        LlmAttachment[] attachments =
        [
            new(VacancyFileName, request.VacancyText),
            new(BaseCvFileName, CvJson.Serialize(request.BaseCv)),
        ];

        return new AdaptationPrompt(text, attachments, OutputFileName, SummaryFileName, prompt.Version);
    }
}
