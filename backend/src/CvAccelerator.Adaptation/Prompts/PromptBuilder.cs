using System.Text.RegularExpressions;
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

/// <summary>Builds the "adapt-cv" prompt from the embedded template <c>Prompts/adapt-cv.md</c>.</summary>
public sealed partial class PromptBuilder
{
    public const string TemplateResourceName = "CvAccelerator.Adaptation.Prompts.adapt-cv.md";
    public const string VacancyFileName = "vacancy.txt";
    public const string BaseCvFileName = "base-cv.json";
    public const string OutputFileName = "adapted-cv.json";
    public const string SummaryFileName = "summary.md";

    private readonly string _template;

    public PromptBuilder()
        : this(LoadEmbeddedTemplate())
    {
    }

    internal PromptBuilder(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        _template = template;
        Version = ParseVersion(template);
    }

    /// <summary>Version from the first line <c>&lt;!-- prompt: adapt-cv v2 --&gt;</c>, e.g. "adapt-cv v2".</summary>
    public string Version { get; }

    public AdaptationPrompt Build(AdaptationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var text = _template
            .Replace("{{VACANCY_FILE}}", VacancyFileName, StringComparison.Ordinal)
            .Replace("{{BASE_CV_FILE}}", BaseCvFileName, StringComparison.Ordinal)
            .Replace("{{OUTPUT_FILE}}", OutputFileName, StringComparison.Ordinal)
            .Replace("{{SUMMARY_FILE}}", SummaryFileName, StringComparison.Ordinal);

        LlmAttachment[] attachments =
        [
            new(VacancyFileName, request.VacancyText),
            new(BaseCvFileName, CvJson.Serialize(request.BaseCv)),
        ];

        return new AdaptationPrompt(text, attachments, OutputFileName, SummaryFileName, Version);
    }

    private static string ParseVersion(string template)
    {
        var firstLine = template.AsSpan().TrimStart('﻿');
        var newLine = firstLine.IndexOfAny('\r', '\n');
        if (newLine >= 0)
            firstLine = firstLine[..newLine];

        var match = VersionLine().Match(firstLine.ToString());
        return match.Success
            ? match.Groups["version"].Value
            : throw new InvalidOperationException(
                "The prompt template must start with a version line like '<!-- prompt: adapt-cv v2 -->'.");
    }

    private static string LoadEmbeddedTemplate()
    {
        using var stream = typeof(PromptBuilder).Assembly.GetManifestResourceStream(TemplateResourceName)
            ?? throw new InvalidOperationException($"Embedded prompt template '{TemplateResourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"^\s*<!--\s*prompt:\s*(?<version>\S.*?)\s*-->\s*$")]
    private static partial Regex VersionLine();
}
