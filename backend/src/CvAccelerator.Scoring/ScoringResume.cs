using System.Text.Json.Serialization;
using CvAccelerator.Core.Cv;
using CvAccelerator.Rendering.Latex;

namespace CvAccelerator.Scoring;

public sealed record ScoringExperience(
    string Title, string Company, string Location, string Years, IReadOnlyList<string> Description);

public sealed record ScoringEducation(string Institution, string Degree, string Years, string? Description);

public sealed record ScoringProject(string Name, string Role, string Years, IReadOnlyList<string> Description);

/// <summary>The fields of Resume Matcher's <c>ResumeData</c> that take part in scoring.</summary>
public sealed record ScoringResume
{
    public string Name { get; init; } = "";
    public string Title { get; init; } = "";
    public string Email { get; init; } = "";
    public string Phone { get; init; } = "";
    public string Location { get; init; } = "";
    public string Summary { get; init; } = "";
    public IReadOnlyList<ScoringExperience> WorkExperience { get; init; } = [];
    public IReadOnlyList<ScoringEducation> Education { get; init; } = [];
    public IReadOnlyList<ScoringProject> Projects { get; init; } = [];
    public IReadOnlyList<string> TechnicalSkills { get; init; } = [];
    public IReadOnlyList<string> Languages { get; init; } = [];
    public IReadOnlyList<string> Certifications { get; init; } = [];
    public IReadOnlyList<string> Awards { get; init; } = [];

    /// <summary>
    /// The text visible in the PDF, in the same dates format. <see cref="CvDocument.Meta"/> is left out on purpose:
    /// its <c>atsKeywords</c> are not on the page and would inflate the keyword match.
    /// </summary>
    public static ScoringResume From(CvDocument cv)
    {
        ArgumentNullException.ThrowIfNull(cv);

        var basics = cv.Basics;
        return new ScoringResume
        {
            Name = basics?.Name ?? "",
            Title = basics?.Label ?? "",
            Email = basics?.Email ?? "",
            Phone = basics?.Phone ?? "",
            Location = string.Join(", ", NonBlank([basics?.Location?.City, basics?.Location?.Region])),
            Summary = basics?.Summary ?? "",
            WorkExperience = [.. (cv.Work ?? []).Select(w => new ScoringExperience(
                w.Position ?? "",
                w.Name ?? "",
                w.Location ?? "",
                DateRangeFormatter.Format(w.StartDate, w.EndDate),
                [.. NonBlank([string.IsNullOrWhiteSpace(w.Description) ? w.Summary : w.Description, .. w.Highlights ?? []])]))],
            Education = [.. (cv.Education ?? []).Select(e => new ScoringEducation(
                e.Institution ?? "",
                string.Join(' ', NonBlank([e.StudyType, e.Area])),
                DateRangeFormatter.Format(e.StartDate, e.EndDate),
                null))],
            Projects = [.. (cv.Projects ?? []).Select(p => new ScoringProject(
                p.Name ?? "",
                string.Join(", ", NonBlank(p.Roles ?? [])),
                DateRangeFormatter.Format(p.StartDate, p.EndDate),
                [.. NonBlank([p.Description, .. p.Highlights ?? []])]))],
            TechnicalSkills = [.. (cv.Skills ?? []).SelectMany(s =>
                NonBlank(s.Keywords ?? []).DefaultIfEmpty(s.Name ?? "")).Where(s => s.Length > 0)],
            Languages = [.. NonBlank((cv.Languages ?? []).Select(l => l.Language))],
            Certifications = [.. NonBlank((cv.Certificates ?? []).Select(c => c.Name))],
            Awards = [.. NonBlank((cv.Awards ?? []).Select(a => a.Title))],
        };
    }

    private static IEnumerable<string> NonBlank(IEnumerable<string?> values) =>
        values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!);
}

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
