using System.Text.Json.Serialization;

namespace CvAccelerator.Core.Scoring;

/// <summary>Vacancy requirements extracted by the LLM, in Resume Matcher's <c>job_keywords</c> format.</summary>
public sealed record JobKeywords
{
    [JsonPropertyName("role")]
    public string? Role { get; init; }

    [JsonPropertyName("required_skills")]
    public IReadOnlyList<string>? RequiredSkills { get; init; }

    [JsonPropertyName("preferred_skills")]
    public IReadOnlyList<string>? PreferredSkills { get; init; }

    [JsonPropertyName("keywords")]
    public IReadOnlyList<string>? Keywords { get; init; }
}
