namespace CvAccelerator.Rendering.Latex;

// Template model. Every string is already escaped LaTeX (or a fragment assembled from escaped parts),
// so the template inserts values as is. Scriban sees members in snake_case.

public sealed record CvTemplateModel
{
    public required LayoutModel Layout { get; init; }
    public required PdfMetadataModel Pdf { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<string> AddressLines { get; init; }
    public required string Summary { get; init; }
    public required IReadOnlyList<SkillModel> Skills { get; init; }
    public required IReadOnlyList<WorkModel> Work { get; init; }
    public required IReadOnlyList<ProjectModel> Projects { get; init; }
    public required IReadOnlyList<EducationModel> Education { get; init; }
    public required IReadOnlyList<CertificateModel> Certificates { get; init; }
    public required IReadOnlyList<AwardModel> Awards { get; init; }
    public required IReadOnlyList<PublicationModel> Publications { get; init; }
    public required IReadOnlyList<VolunteerModel> Volunteer { get; init; }
}

/// <summary>
/// LaTeX dimensions with units, invariant culture, at most two decimals. Section skips, paragraph and bullet spacing
/// are glue with a stretch component ("6pt plus 3pt"); it only takes effect with <see cref="FlushBottom"/>.
/// </summary>
public sealed record LayoutModel
{
    /// <summary>Font size in pt, without unit (argument of \setresumefontsize).</summary>
    public required string FontSize { get; init; }

    /// <summary>baselineskip in pt, without unit (argument of \setresumefontsize).</summary>
    public required string BaselineSkip { get; init; }

    public required string Margin { get; init; }
    public required string NameSkip { get; init; }
    public required string AddressSkip { get; init; }
    public required string SectionSkip { get; init; }
    public required string SectionLineSkip { get; init; }
    public required string ParSkip { get; init; }
    public required string BulletSep { get; init; }
    public required string JobSkip { get; init; }

    /// <summary>\flushbottom (stretch spacing to the bottom margin) instead of \raggedbottom.</summary>
    public required bool FlushBottom { get; init; }
}

public sealed record PdfMetadataModel(string Title, string Author, string Subject, string Keywords);

public sealed record SkillModel(string Name, string Keywords);

public sealed record WorkModel(
    string Position,
    string Company,
    string Location,
    string Dates,
    string Description,
    IReadOnlyList<string> Highlights);

public sealed record ProjectModel(
    string Name,
    string Dates,
    string Context,
    string Link,
    string Description,
    IReadOnlyList<string> Highlights);

public sealed record EducationModel(string Title, string Institution, string Dates);

public sealed record CertificateModel(string Name, string Issuer, string Date);

public sealed record AwardModel(string Title, string Awarder, string Date, string Summary);

public sealed record PublicationModel(string Name, string Publisher, string Date);

public sealed record VolunteerModel(
    string Position,
    string Organization,
    string Dates,
    string Summary,
    IReadOnlyList<string> Highlights);
