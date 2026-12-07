using System.Text.Json;
using System.Text.Json.Serialization;
using CvAccelerator.Core.Cv;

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

    /// <summary>
    /// The extracted terms the base CV already has, with the CV text they were found by: a hint for the skill choice
    /// only, not used by <see cref="Restrict"/> or the prompts. <c>null</c> — not matched (a job saved before the field
    /// existed, or a prompt without it). A malformed value reads as <c>null</c>, malformed entries are skipped.
    /// </summary>
    [JsonPropertyName("in_cv")]
    [JsonConverter(typeof(LenientSkillInCvListConverter))]
    public IReadOnlyList<SkillInCv>? InCv { get; init; }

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

    /// <summary>
    /// Keeps only the <see cref="InCv"/> marks that hold: the term is a safe extracted term (written as in the lists), the
    /// evidence is a safe string found (<see cref="TermMatcher.Contains"/>) in a visible field of
    /// <paramref name="baseCv"/> (<see cref="CvVisibleText"/>), one mark per term — the first that holds. Without
    /// <paramref name="baseCv"/> (a regeneration carries the marks over) the evidence is not looked up in a CV.
    /// <see cref="InCv"/> <c>null</c> stays <c>null</c>.
    /// </summary>
    public JobKeywords WithCheckedInCv(CvDocument? baseCv)
    {
        if (InCv is null)
            return this;

        var terms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var term in AllTerms().Where(IsSafeTerm).Select(t => t.Trim()))
            terms.TryAdd(term, term);

        var fields = baseCv is null ? null : CvVisibleText.Enumerate(baseCv).Select(f => f.Text).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var kept = new List<SkillInCv>();
        foreach (var mark in InCv)
        {
            if (mark?.Term is null || !terms.TryGetValue(mark.Term.Trim(), out var term) || seen.Contains(term))
                continue;
            if (!IsSafeTerm(mark.Evidence))
                continue;

            var evidence = mark.Evidence.Trim();
            if (fields is not null && !fields.Any(f => TermMatcher.Contains(f, evidence)))
                continue;

            seen.Add(term);
            kept.Add(new SkillInCv(term, evidence));
        }

        return this with { InCv = kept };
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

/// <summary>An extracted term the base CV already has.</summary>
/// <param name="Term">The term as written in the <see cref="JobKeywords"/> lists.</param>
/// <param name="Evidence">The CV text it was found by, e.g. "ASP.NET Core" for ".NET".</param>
public sealed record SkillInCv(
    [property: JsonPropertyName("term")] string Term,
    [property: JsonPropertyName("evidence")] string Evidence);

/// <summary>
/// Reads <see cref="JobKeywords.InCv"/> from an LLM answer without failing it: anything but an array is <c>null</c>,
/// entries without string <c>term</c> and <c>evidence</c> are skipped.
/// </summary>
internal sealed class LenientSkillInCvListConverter : JsonConverter<IReadOnlyList<SkillInCv>?>
{
    public override bool HandleNull => true;

    public override IReadOnlyList<SkillInCv>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            return null;

        var marks = new List<SkillInCv>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("term", out var term) && term.ValueKind == JsonValueKind.String
                && item.TryGetProperty("evidence", out var evidence) && evidence.ValueKind == JsonValueKind.String)
            {
                marks.Add(new SkillInCv(term.GetString()!, evidence.GetString()!));
            }
        }

        return marks;
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<SkillInCv>? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartArray();
        foreach (var mark in value)
        {
            writer.WriteStartObject();
            writer.WriteString("term", mark.Term);
            writer.WriteString("evidence", mark.Evidence);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }
}
