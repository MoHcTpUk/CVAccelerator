using System.Text.Json.Serialization;

namespace CvAccelerator.Core.Scoring;

/// <summary>Vacancy requirements extracted by the LLM, in Resume Matcher's <c>job_keywords</c> format.</summary>
public sealed record JobKeywords
{
    /// <summary>Longest term passed on to prompts and offered for selection.</summary>
    public const int MaxTermLength = 80;

    [JsonPropertyName("role")]
    public string? Role { get; init; }

    [JsonPropertyName("required_skills")]
    public IReadOnlyList<string>? RequiredSkills { get; init; }

    [JsonPropertyName("preferred_skills")]
    public IReadOnlyList<string>? PreferredSkills { get; init; }

    [JsonPropertyName("keywords")]
    public IReadOnlyList<string>? Keywords { get; init; }

    /// <summary>The terms of the three lists in posting order, without case-insensitive duplicates.</summary>
    public IReadOnlyList<string> AllTerms() =>
        [.. (RequiredSkills ?? []).Concat(PreferredSkills ?? []).Concat(Keywords ?? []).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Only safe terms (<see cref="IsSafeTerm"/>), trimmed, each in the first list it appears in: what the user
    /// chooses from.
    /// </summary>
    public JobKeywords Sanitized()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> Take(IReadOnlyList<string>? terms) => [.. SafeTerms(terms).Where(seen.Add)];

        return this with
        {
            RequiredSkills = Take(RequiredSkills),
            PreferredSkills = Take(PreferredSkills),
            Keywords = Take(Keywords),
        };
    }

    /// <summary>Each list keeps only the selected terms; <see cref="Role"/> stays. Used for the ATS score.</summary>
    public JobKeywords Restrict(SkillSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        var selected = selection.Selected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> Keep(IReadOnlyList<string>? terms) => [.. (terms ?? []).Where(t => selected.Contains(t.Trim()))];

        return this with
        {
            RequiredSkills = Keep(RequiredSkills),
            PreferredSkills = Keep(PreferredSkills),
            Keywords = Keep(Keywords),
        };
    }

    /// <summary>Safe terms, trimmed, without case-insensitive duplicates.</summary>
    public static List<string> SafeTerms(IReadOnlyList<string>? terms) =>
        [.. (terms ?? []).Where(IsSafeTerm).Select(t => t.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// A short single-line term that cannot close a JSON fence in a prompt: the terms come from the untrusted vacancy.
    /// </summary>
    public static bool IsSafeTerm(string? term) =>
        !string.IsNullOrWhiteSpace(term)
        && term.Length <= MaxTermLength
        && !term.Any(c => char.IsControl(c) || c == '`');
}
