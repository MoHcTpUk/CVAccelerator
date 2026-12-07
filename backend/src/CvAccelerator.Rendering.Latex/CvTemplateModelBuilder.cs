using System.Globalization;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Rendering;

namespace CvAccelerator.Rendering.Latex;

/// <summary>
/// Builds the template model from a CV. Escaping happens here, not in the template: the model contains only
/// escaped strings and LaTeX fragments assembled by this code from escaped parts.
/// </summary>
public sealed class CvTemplateModelBuilder
{
    public const int MaxAddressLines = 3;
    public const int MaxPdfKeywords = 40;
    public const int MaxSkillKeywordLength = 40;

    public const string LanguagesSkillName = "Spoken Languages";

    private const string AddressSeparator = @" \\ ";
    private const string ListSeparator = ", ";

    public CvTemplateModel Build(CvDocument cv, LayoutOptions layout)
    {
        ArgumentNullException.ThrowIfNull(cv);
        ArgumentNullException.ThrowIfNull(layout);

        var basics = cv.Basics ?? new CvBasics();

        return new CvTemplateModel
        {
            Layout = BuildLayout(layout),
            Pdf = BuildPdfMetadata(cv),
            Name = Text(basics.Name),
            AddressLines = BuildAddressLines(basics),
            Summary = Text(basics.Summary),
            Skills = BuildSkills(cv),
            Work = [.. Items(cv.Work).Select(BuildWork).Where(w => !IsEmpty(w.Position, w.Company, w.Description) || w.Highlights.Count > 0)],
            Projects = [.. Items(cv.Projects).Select(BuildProject).Where(p => !IsEmpty(p.Name, p.Description) || p.Highlights.Count > 0)],
            Education = [.. Items(cv.Education).Select(BuildEducation).Where(e => !IsEmpty(e.Title, e.Institution))],
            Certificates = [.. Items(cv.Certificates)
                .Select(c => new CertificateModel(Text(c.Name), Text(c.Issuer), DateRangeFormatter.FormatDate(c.Date)))
                .Where(c => !IsEmpty(c.Name))],
            Awards = [.. Items(cv.Awards)
                .Select(a => new AwardModel(Text(a.Title), Text(a.Awarder), DateRangeFormatter.FormatDate(a.Date), Text(a.Summary)))
                .Where(a => !IsEmpty(a.Title))],
            Publications = [.. Items(cv.Publications)
                .Select(p => new PublicationModel(Text(p.Name), Text(p.Publisher), DateRangeFormatter.FormatDate(p.ReleaseDate)))
                .Where(p => !IsEmpty(p.Name))],
            Volunteer = [.. Items(cv.Volunteer).Select(BuildVolunteer).Where(v => !IsEmpty(v.Position, v.Organization, v.Summary) || v.Highlights.Count > 0)],
        };
    }

    private static LayoutModel BuildLayout(LayoutOptions layout) => new()
    {
        FontSize = Number(layout.FontSizePt),
        BaselineSkip = Number(layout.BaselineSkipPt),
        Margin = Number(layout.MarginIn) + "in",
        NameSkip = Pt(layout.NameSkipPt),
        AddressSkip = Pt(layout.AddressSkipPt),
        SectionSkip = Glue(layout, layout.SectionSkipPt, SectionStretch(layout.SectionSkipPt)),
        SectionLineSkip = Glue(layout, layout.SectionLineSkipPt, SectionStretch(layout.SectionLineSkipPt)),
        ParSkip = Glue(layout, layout.ParSkipPt, ParStretchRatio * layout.BaselineSkipPt),
        BulletSep = Glue(layout, layout.BulletSepPt, BulletStretchPt),
        JobSkip = Pt(layout.JobSkipPt),
        FlushBottom = layout.FlushBottom,
    };

    // Stretch of the vertical spacing with LayoutOptions.FlushBottom. Together with the stretch of the list spacing in
    // the class (\parsep, \topsep) it absorbs the last few percent of an almost full page. Without FlushBottom the
    // spacing stays rigid: even under \raggedbottom, stretch lowers the badness of short pages and moves page breaks
    // earlier, which would leave a multi-page CV with an emptier first page.
    private const decimal SectionStretchRatio = 0.5m;
    private const decimal MinSectionStretchPt = 2m;
    private const decimal ParStretchRatio = 0.15m;
    private const decimal BulletStretchPt = 1m;

    private static decimal SectionStretch(decimal skipPt) => Math.Max(SectionStretchRatio * skipPt, MinSectionStretchPt);

    private static string Glue(LayoutOptions layout, decimal valuePt, decimal stretchPt) =>
        layout.FlushBottom ? $"{Pt(valuePt)} plus {Pt(stretchPt)}" : Pt(valuePt);

    private static PdfMetadataModel BuildPdfMetadata(CvDocument cv)
    {
        var name = Text(cv.Basics?.Name);
        var role = Text(FirstNonBlank(cv.Meta?.TargetPosition, cv.Basics?.Label));

        var title = string.Join(" - ", new[] { name, role }.Where(s => s.Length > 0));
        title = title.Length == 0 ? "CV" : title + " CV";

        var atsKeywords = NonBlank(cv.Meta?.AtsKeywords).ToList();
        var keywords = atsKeywords.Count > 0
            ? atsKeywords
            : Items(cv.Skills)
                .SelectMany(s => NonBlank(s.Keywords))
                .Where(k => k.Length <= MaxSkillKeywordLength);

        var uniqueKeywords = keywords
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxPdfKeywords)
            .Select(Text);

        return new PdfMetadataModel(title, name, "Curriculum Vitae", string.Join(ListSeparator, uniqueKeywords));
    }

    private static List<string> BuildAddressLines(CvBasics basics)
    {
        var location = basics.Location;
        var place = Join(ListSeparator, location?.City, location?.Region);
        if (place.Length == 0)
            place = Text(location?.Address);

        var links = Items(basics.Profiles).Select(BuildProfile).Append(Link(basics.Url));

        // ATS: contact details as plain text in the conventional order, links on their own line.
        IEnumerable<IEnumerable<string>> lines =
        [
            [place, Text(basics.Phone), Text(basics.Email)],
            links,
        ];

        return [.. lines
            .Select(line => string.Join(AddressSeparator, line.Where(item => item.Length > 0)))
            .Where(line => line.Length > 0)
            .Take(MaxAddressLines)];
    }

    private static string BuildProfile(CvProfile profile) =>
        string.IsNullOrWhiteSpace(profile.Url)
            ? Join(": ", profile.Network, profile.Username)
            : Link(profile.Url);

    private static List<SkillModel> BuildSkills(CvDocument cv)
    {
        var skills = new List<SkillModel>();

        foreach (var skill in Items(cv.Skills))
        {
            var keywords = string.Join(ListSeparator, NonBlank(skill.Keywords).Select(Text));
            if (keywords.Length == 0)
                keywords = Text(skill.Level);

            var name = Text(skill.Name);
            if (name.Length > 0 || keywords.Length > 0)
                skills.Add(new SkillModel(name, keywords));
        }

        var languages = string.Join(ListSeparator, Items(cv.Languages)
            .Where(l => !string.IsNullOrWhiteSpace(l.Language))
            .Select(l => string.IsNullOrWhiteSpace(l.Fluency)
                ? Text(l.Language)
                : $"{Text(l.Language)} ({Text(l.Fluency)})"));

        // "Spoken Languages", not "Languages": ATS and recruiters read the latter as programming languages.
        if (languages.Length > 0)
            skills.Add(new SkillModel(LanguagesSkillName, languages));

        return skills;
    }

    private static WorkModel BuildWork(CvWork work) => new(
        Text(work.Position),
        Text(work.Name),
        Text(work.Location),
        DateRangeFormatter.Format(work.StartDate, work.EndDate),
        Text(FirstNonBlank(work.Description, work.Summary)),
        Highlights(work.Highlights));

    private static ProjectModel BuildProject(CvProject project)
    {
        var context = Text(project.Entity);
        if (context.Length == 0)
            context = string.Join(ListSeparator, NonBlank(project.Roles).Select(Text));

        return new ProjectModel(
            Text(project.Name),
            DateRangeFormatter.Format(project.StartDate, project.EndDate),
            context,
            Link(project.Url),
            Text(project.Description),
            Highlights(project.Highlights));
    }

    private static EducationModel BuildEducation(CvEducation education)
    {
        var studyType = Text(education.StudyType);
        var area = Text(education.Area);
        var title = studyType.Length > 0 && area.Length > 0
            ? $"{studyType} in {area}"
            : studyType + area;

        return new EducationModel(
            title,
            Text(education.Institution),
            DateRangeFormatter.Format(education.StartDate, education.EndDate));
    }

    private static VolunteerModel BuildVolunteer(CvVolunteer volunteer) => new(
        Text(volunteer.Position),
        Text(volunteer.Organization),
        DateRangeFormatter.Format(volunteer.StartDate, volunteer.EndDate),
        Text(volunteer.Summary),
        Highlights(volunteer.Highlights));

    private static string Text(string? value) => LatexEscaper.EscapeText(value);

    /// <summary>\href{url}{display}, or "" when there is no URL.</summary>
    private static string Link(string? url) =>
        string.IsNullOrWhiteSpace(url)
            ? ""
            : $@"\href{{{LatexEscaper.EscapeUrl(url.Trim())}}}{{{LatexEscaper.UrlDisplayText(url)}}}";

    private static string Join(string separator, params string?[] values) =>
        string.Join(separator, values.Select(Text).Where(v => v.Length > 0));

    private static List<string> Highlights(IReadOnlyList<string>? highlights) =>
        [.. NonBlank(highlights).Select(Text)];

    private static IEnumerable<T> Items<T>(IReadOnlyList<T>? items) where T : class =>
        items?.Where(i => i is not null) ?? [];

    private static IEnumerable<string> NonBlank(IReadOnlyList<string>? values) =>
        values?.Where(v => !string.IsNullOrWhiteSpace(v)) ?? [];

    private static string? FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static bool IsEmpty(params string[] values) => values.All(v => v.Length == 0);

    private static string Pt(decimal value) => Number(value) + "pt";

    private static string Number(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);
}
