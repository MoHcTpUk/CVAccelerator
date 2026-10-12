using System.Text.Json;
using System.Text.Json.Serialization;

namespace CvAccelerator.Core.Cv;

/// <summary>CV in JSON Resume v1.0.0 format (https://jsonresume.org/schema).</summary>
public sealed record CvDocument
{
    public CvBasics? Basics { get; init; }
    public IReadOnlyList<CvWork>? Work { get; init; }
    public IReadOnlyList<CvVolunteer>? Volunteer { get; init; }
    public IReadOnlyList<CvEducation>? Education { get; init; }
    public IReadOnlyList<CvAward>? Awards { get; init; }
    public IReadOnlyList<CvCertificate>? Certificates { get; init; }
    public IReadOnlyList<CvPublication>? Publications { get; init; }
    public IReadOnlyList<CvSkill>? Skills { get; init; }
    public IReadOnlyList<CvLanguage>? Languages { get; init; }
    public IReadOnlyList<CvInterest>? Interests { get; init; }
    public IReadOnlyList<CvReference>? References { get; init; }
    public IReadOnlyList<CvProject>? Projects { get; init; }
    public CvMeta? Meta { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvBasics
{
    public string? Name { get; init; }
    public string? Label { get; init; }
    public string? Image { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? Url { get; init; }
    public string? Summary { get; init; }
    public CvLocation? Location { get; init; }
    public IReadOnlyList<CvProfile>? Profiles { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvLocation
{
    public string? Address { get; init; }
    public string? PostalCode { get; init; }
    public string? City { get; init; }
    public string? CountryCode { get; init; }
    public string? Region { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvProfile
{
    public string? Network { get; init; }
    public string? Username { get; init; }
    public string? Url { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvWork
{
    public string? Name { get; init; }
    public string? Location { get; init; }
    public string? Description { get; init; }
    public string? Position { get; init; }
    public string? Url { get; init; }
    public string? StartDate { get; init; }
    public string? EndDate { get; init; }
    public string? Summary { get; init; }
    public IReadOnlyList<string>? Highlights { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvVolunteer
{
    public string? Organization { get; init; }
    public string? Position { get; init; }
    public string? Url { get; init; }
    public string? StartDate { get; init; }
    public string? EndDate { get; init; }
    public string? Summary { get; init; }
    public IReadOnlyList<string>? Highlights { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvEducation
{
    public string? Institution { get; init; }
    public string? Url { get; init; }
    public string? Area { get; init; }
    public string? StudyType { get; init; }
    public string? StartDate { get; init; }
    public string? EndDate { get; init; }
    public string? Score { get; init; }
    public IReadOnlyList<string>? Courses { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvAward
{
    public string? Title { get; init; }
    public string? Date { get; init; }
    public string? Awarder { get; init; }
    public string? Summary { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvCertificate
{
    public string? Name { get; init; }
    public string? Date { get; init; }
    public string? Url { get; init; }
    public string? Issuer { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvPublication
{
    public string? Name { get; init; }
    public string? Publisher { get; init; }
    public string? ReleaseDate { get; init; }
    public string? Url { get; init; }
    public string? Summary { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvSkill
{
    public string? Name { get; init; }
    public string? Level { get; init; }
    public IReadOnlyList<string>? Keywords { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvLanguage
{
    public string? Language { get; init; }
    public string? Fluency { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvInterest
{
    public string? Name { get; init; }
    public IReadOnlyList<string>? Keywords { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvReference
{
    public string? Name { get; init; }
    public string? Reference { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvProject
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string>? Highlights { get; init; }
    public IReadOnlyList<string>? Keywords { get; init; }
    public string? StartDate { get; init; }
    public string? EndDate { get; init; }
    public string? Url { get; init; }
    public IReadOnlyList<string>? Roles { get; init; }
    public string? Entity { get; init; }
    public string? Type { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record CvMeta
{
    public string? Canonical { get; init; }
    public string? Version { get; init; }
    public string? LastModified { get; init; }

    // CV Accelerator extensions (JSON Resume allows extra fields in "meta"); filled by the LLM.
    public string? TargetCompany { get; init; }
    public string? TargetPosition { get; init; }
    public IReadOnlyList<string>? AtsKeywords { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}
