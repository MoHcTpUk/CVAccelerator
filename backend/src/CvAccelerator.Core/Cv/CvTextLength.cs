using System.Globalization;

namespace CvAccelerator.Core.Cv;

/// <summary>
/// Length of a CV in visible characters: the text the LaTeX template prints on the page, before LaTeX escaping. Walks
/// the same fields as <c>CvTemplateModelBuilder</c> (Rendering.Latex), with the same fallbacks and separators. Profile
/// and project URLs, <c>meta</c>, <c>$schema</c> and fields the template does not print are not counted. Keep this in
/// sync with the builder when the template gets new fields.
/// </summary>
public static class CvTextLength
{
    // Separators as the page shows them: ", " in lists, " -- " (an en dash with spaces) between dates.
    private const int ListSeparator = 2;
    private const int DateSeparator = 3;
    private const string Present = "Present";
    private const string LanguagesSkillName = "Spoken Languages";

    private static readonly string[] MonthFormats = ["yyyy-MM", "yyyy-MM-dd"];

    public static int Count(CvDocument cv)
    {
        ArgumentNullException.ThrowIfNull(cv);

        var basics = cv.Basics ?? new CvBasics();
        return Text(basics.Name)
            + Address(basics)
            + Text(basics.Summary)
            + Skills(cv)
            + Items(cv.Work).Sum(Work)
            + Items(cv.Projects).Sum(Project)
            + Items(cv.Education).Sum(Education)
            + Items(cv.Certificates).Sum(c => Text(c.Name) == 0 ? 0 : Text(c.Name) + Text(c.Issuer) + Date(c.Date))
            + Items(cv.Awards).Sum(a => Text(a.Title) == 0 ? 0 : Text(a.Title) + Text(a.Awarder) + Date(a.Date) + Text(a.Summary))
            + Items(cv.Publications).Sum(p => Text(p.Name) == 0 ? 0 : Text(p.Name) + Text(p.Publisher) + Date(p.ReleaseDate))
            + Items(cv.Volunteer).Sum(Volunteer);
    }

    /// <summary>City and region (or the address), phone, email; profiles without a URL as "network: username".</summary>
    private static int Address(CvBasics basics)
    {
        var location = basics.Location;
        var place = Joined(ListSeparator, location?.City, location?.Region);
        if (place == 0)
            place = Text(location?.Address);

        var profiles = Items(basics.Profiles)
            .Where(p => string.IsNullOrWhiteSpace(p.Url))
            .Sum(p => Joined(2, p.Network, p.Username));

        return place + Text(basics.Phone) + Text(basics.Email) + profiles;
    }

    private static int Skills(CvDocument cv)
    {
        var total = 0;
        foreach (var skill in Items(cv.Skills))
        {
            var keywords = List(skill.Keywords);
            if (keywords == 0)
                keywords = Text(skill.Level);
            total += Text(skill.Name) + keywords;
        }

        var languages = Items(cv.Languages)
            .Where(l => !string.IsNullOrWhiteSpace(l.Language))
            .Select(l => Text(l.Language) + (string.IsNullOrWhiteSpace(l.Fluency) ? 0 : Text(l.Fluency) + 3))
            .ToList();
        if (languages.Count > 0)
            total += LanguagesSkillName.Length + languages.Sum() + ListSeparator * (languages.Count - 1);

        return total;
    }

    private static int Work(CvWork work)
    {
        var description = Text(FirstNonBlank(work.Description, work.Summary));
        var highlights = Highlights(work.Highlights);
        var heading = Text(work.Position) + Text(work.Name);
        if (heading + description == 0 && highlights == 0)
            return 0;

        return heading + Text(work.Location) + DateRange(work.StartDate, work.EndDate) + description + highlights;
    }

    private static int Project(CvProject project)
    {
        var context = Text(project.Entity);
        if (context == 0)
            context = List(project.Roles);

        var highlights = Highlights(project.Highlights);
        var main = Text(project.Name) + Text(project.Description);
        if (main == 0 && highlights == 0)
            return 0;

        return main + DateRange(project.StartDate, project.EndDate) + context + highlights;
    }

    private static int Education(CvEducation education)
    {
        var studyType = Text(education.StudyType);
        var area = Text(education.Area);
        var title = studyType + area + (studyType > 0 && area > 0 ? " in ".Length : 0);
        var institution = Text(education.Institution);
        if (title + institution == 0)
            return 0;

        return title + institution + DateRange(education.StartDate, education.EndDate);
    }

    private static int Volunteer(CvVolunteer volunteer)
    {
        var main = Text(volunteer.Position) + Text(volunteer.Organization) + Text(volunteer.Summary);
        var highlights = Highlights(volunteer.Highlights);
        if (main == 0 && highlights == 0)
            return 0;

        return main + DateRange(volunteer.StartDate, volunteer.EndDate) + highlights;
    }

    /// <summary>As <c>DateRangeFormatter.Format</c>: "Mar 2022 – Present", "2013", "".</summary>
    private static int DateRange(string? start, string? end)
    {
        var from = Date(start);
        var to = Date(end);
        return (from, to) switch
        {
            (0, 0) => 0,
            (0, _) => to,
            (_, 0) => from + DateSeparator + Present.Length,
            _ => from + DateSeparator + to,
        };
    }

    /// <summary>As <c>DateRangeFormatter.FormatDate</c>: "yyyy" as is, "yyyy-MM[-dd]" as "Mar 2022", anything else as is.</summary>
    private static int Date(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return 0;

        var trimmed = value.Trim();
        if (trimmed.Length == 4 && trimmed.All(char.IsAsciiDigit))
            return 4;

        return DateTime.TryParseExact(trimmed, MonthFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString("MMM yyyy", CultureInfo.InvariantCulture).Length
            : Text(trimmed);
    }

    private static int Highlights(IReadOnlyList<string>? highlights) => NonBlank(highlights).Sum(Text);

    /// <summary>Non-blank values joined by ", ".</summary>
    private static int List(IReadOnlyList<string>? values) => Joined(ListSeparator, [.. NonBlank(values)]);

    private static int Joined(int separator, params string?[] values)
    {
        var lengths = values.Select(Text).Where(l => l > 0).ToList();
        return lengths.Count == 0 ? 0 : lengths.Sum() + separator * (lengths.Count - 1);
    }

    /// <summary>
    /// As <c>LatexEscaper.EscapeText</c> prints it, before escaping: whitespace runs collapsed into one space, no
    /// leading or trailing whitespace, control characters dropped.
    /// </summary>
    private static int Text(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return 0;

        var length = 0;
        var pendingSpace = false;
        foreach (var c in value)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = length > 0;
                continue;
            }

            if (char.GetUnicodeCategory(c) == UnicodeCategory.Control)
                continue;

            if (pendingSpace)
            {
                length++;
                pendingSpace = false;
            }

            length++;
        }

        return length;
    }

    private static IEnumerable<T> Items<T>(IReadOnlyList<T>? items) where T : class =>
        items?.Where(i => i is not null) ?? [];

    private static IEnumerable<string> NonBlank(IReadOnlyList<string>? values) =>
        values?.Where(v => !string.IsNullOrWhiteSpace(v)) ?? [];

    private static string? FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
}
