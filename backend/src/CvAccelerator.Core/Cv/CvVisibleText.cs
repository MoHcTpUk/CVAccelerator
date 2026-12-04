using System.Globalization;

namespace CvAccelerator.Core.Cv;

/// <summary>
/// The text the LaTeX template prints on the page, field by field, before LaTeX escaping. Walks the same fields as
/// <c>CvTemplateModelBuilder</c> (Rendering.Latex), with the same fallbacks; profile and project URLs, <c>meta</c>,
/// <c>$schema</c> and fields the template does not print are left out. <see cref="CvTextLength"/> counts these pieces,
/// so the length limit and the skill check see the same text. Keep this in sync with the builder when the template
/// gets new fields.
/// </summary>
public static class CvVisibleText
{
    // Separators as the page shows them: ", " in lists, " -- " (an en dash with spaces) between dates.
    private const string ListSeparator = ", ";
    private const string DateSeparator = " – ";
    private const string ProfileSeparator = ": ";
    private const string Present = "Present";
    private const string LanguagesSkillName = "Spoken Languages";
    private const string DegreeSeparator = " in ";

    private static readonly string[] MonthFormats = ["yyyy-MM", "yyyy-MM-dd"];

    /// <summary>
    /// Visible fields with their JSON paths, e.g. <c>basics.summary</c>, <c>work[1].highlights[2]</c>,
    /// <c>skills[0].keywords[3]</c>. Dates come formatted as printed ("Mar 2022"); other values as stored.
    /// </summary>
    public static IEnumerable<(string Path, string Text)> Enumerate(CvDocument cv)
    {
        ArgumentNullException.ThrowIfNull(cv);
        return Pieces(cv).Where(p => p.Path is not null).Select(p => (p.Path!, p.Text));
    }

    /// <summary>A visible field (<see cref="Path"/> set) or a literal the template adds (<see cref="Path"/> <c>null</c>).</summary>
    internal readonly record struct Piece(string? Path, string Text)
    {
        public static Piece Literal(string text) => new(null, text);
    }

    internal static IEnumerable<Piece> Pieces(CvDocument cv)
    {
        var basics = cv.Basics ?? new CvBasics();
        return [
            .. Field("basics.name", basics.Name),
            .. Address(basics),
            .. Field("basics.summary", basics.Summary),
            .. Skills(cv),
            .. Items(cv.Work).SelectMany(w => Work(w.Item, $"work[{w.Index}]")),
            .. Items(cv.Projects).SelectMany(p => Project(p.Item, $"projects[{p.Index}]")),
            .. Items(cv.Education).SelectMany(e => Education(e.Item, $"education[{e.Index}]")),
            .. Items(cv.Certificates).SelectMany(c => Certificate(c.Item, $"certificates[{c.Index}]")),
            .. Items(cv.Awards).SelectMany(a => Award(a.Item, $"awards[{a.Index}]")),
            .. Items(cv.Publications).SelectMany(p => Publication(p.Item, $"publications[{p.Index}]")),
            .. Items(cv.Volunteer).SelectMany(v => Volunteer(v.Item, $"volunteer[{v.Index}]")),
        ];
    }

    /// <summary>
    /// As <c>LatexEscaper.EscapeText</c> prints it, before escaping: whitespace runs collapsed into one space, no
    /// leading or trailing whitespace, control characters dropped.
    /// </summary>
    internal static int VisibleLength(string? value)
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

    /// <summary>City and region (or the address), phone, email; profiles without a URL as "network: username".</summary>
    private static List<Piece> Address(CvBasics basics)
    {
        var location = basics.Location;
        var pieces = Joined(ListSeparator, ("basics.location.city", location?.City), ("basics.location.region", location?.Region));
        if (pieces.Count == 0)
            pieces = Field("basics.location.address", location?.Address);

        pieces.AddRange(Field("basics.phone", basics.Phone));
        pieces.AddRange(Field("basics.email", basics.Email));
        foreach (var (profile, i) in Items(basics.Profiles))
        {
            if (string.IsNullOrWhiteSpace(profile.Url))
            {
                pieces.AddRange(Joined(
                    ProfileSeparator,
                    ($"basics.profiles[{i}].network", profile.Network),
                    ($"basics.profiles[{i}].username", profile.Username)));
            }
        }

        return pieces;
    }

    private static List<Piece> Skills(CvDocument cv)
    {
        var pieces = new List<Piece>();
        foreach (var (skill, i) in Items(cv.Skills))
        {
            pieces.AddRange(Field($"skills[{i}].name", skill.Name));
            var keywords = List($"skills[{i}].keywords", skill.Keywords);
            pieces.AddRange(keywords.Count > 0 ? keywords : Field($"skills[{i}].level", skill.Level));
        }

        var languages = Items(cv.Languages).Where(l => !string.IsNullOrWhiteSpace(l.Item.Language)).ToList();
        if (languages.Count > 0)
        {
            pieces.Add(Piece.Literal(LanguagesSkillName));
            for (var n = 0; n < languages.Count; n++)
            {
                var (language, i) = languages[n];
                if (n > 0)
                    pieces.Add(Piece.Literal(ListSeparator));
                pieces.AddRange(Field($"languages[{i}].language", language.Language));
                if (!string.IsNullOrWhiteSpace(language.Fluency))
                {
                    pieces.Add(Piece.Literal(" ("));
                    pieces.AddRange(Field($"languages[{i}].fluency", language.Fluency));
                    pieces.Add(Piece.Literal(")"));
                }
            }
        }

        return pieces;
    }

    private static List<Piece> Work(CvWork work, string path)
    {
        var description = string.IsNullOrWhiteSpace(work.Description)
            ? Field($"{path}.summary", work.Summary)
            : Field($"{path}.description", work.Description);
        var highlights = Highlights($"{path}.highlights", work.Highlights);
        List<Piece> heading = [.. Field($"{path}.position", work.Position), .. Field($"{path}.name", work.Name)];
        if (heading.Count + description.Count == 0 && highlights.Count == 0)
            return [];

        return [
            .. heading,
            .. Field($"{path}.location", work.Location),
            .. DateRange(path, "startDate", work.StartDate, "endDate", work.EndDate),
            .. description,
            .. highlights,
        ];
    }

    private static List<Piece> Project(CvProject project, string path)
    {
        var context = Field($"{path}.entity", project.Entity);
        if (context.Count == 0)
            context = List($"{path}.roles", project.Roles);

        var highlights = Highlights($"{path}.highlights", project.Highlights);
        List<Piece> main = [.. Field($"{path}.name", project.Name), .. Field($"{path}.description", project.Description)];
        if (main.Count == 0 && highlights.Count == 0)
            return [];

        return [.. main, .. DateRange(path, "startDate", project.StartDate, "endDate", project.EndDate), .. context, .. highlights];
    }

    private static List<Piece> Education(CvEducation education, string path)
    {
        var studyType = Field($"{path}.studyType", education.StudyType);
        var area = Field($"{path}.area", education.Area);
        List<Piece> title = studyType.Count > 0 && area.Count > 0
            ? [.. studyType, Piece.Literal(DegreeSeparator), .. area]
            : [.. studyType, .. area];
        var institution = Field($"{path}.institution", education.Institution);
        if (title.Count + institution.Count == 0)
            return [];

        return [.. title, .. institution, .. DateRange(path, "startDate", education.StartDate, "endDate", education.EndDate)];
    }

    private static List<Piece> Certificate(CvCertificate certificate, string path)
    {
        var name = Field($"{path}.name", certificate.Name);
        return name.Count == 0
            ? []
            : [.. name, .. Field($"{path}.issuer", certificate.Issuer), .. Date($"{path}.date", certificate.Date)];
    }

    private static List<Piece> Award(CvAward award, string path)
    {
        var title = Field($"{path}.title", award.Title);
        return title.Count == 0
            ? []
            : [
                .. title,
                .. Field($"{path}.awarder", award.Awarder),
                .. Date($"{path}.date", award.Date),
                .. Field($"{path}.summary", award.Summary),
            ];
    }

    private static List<Piece> Publication(CvPublication publication, string path)
    {
        var name = Field($"{path}.name", publication.Name);
        return name.Count == 0
            ? []
            : [.. name, .. Field($"{path}.publisher", publication.Publisher), .. Date($"{path}.releaseDate", publication.ReleaseDate)];
    }

    private static List<Piece> Volunteer(CvVolunteer volunteer, string path)
    {
        List<Piece> main =
        [
            .. Field($"{path}.position", volunteer.Position),
            .. Field($"{path}.organization", volunteer.Organization),
            .. Field($"{path}.summary", volunteer.Summary),
        ];
        var highlights = Highlights($"{path}.highlights", volunteer.Highlights);
        if (main.Count == 0 && highlights.Count == 0)
            return [];

        return [.. main, .. DateRange(path, "startDate", volunteer.StartDate, "endDate", volunteer.EndDate), .. highlights];
    }

    /// <summary>As <c>DateRangeFormatter.Format</c>: "Mar 2022 – Present", "2013", "".</summary>
    private static List<Piece> DateRange(string path, string startName, string? start, string endName, string? end)
    {
        var from = Date($"{path}.{startName}", start);
        var to = Date($"{path}.{endName}", end);
        return (from.Count, to.Count) switch
        {
            (0, 0) => [],
            (0, _) => to,
            (_, 0) => [.. from, Piece.Literal(DateSeparator), Piece.Literal(Present)],
            _ => [.. from, Piece.Literal(DateSeparator), .. to],
        };
    }

    /// <summary>As <c>DateRangeFormatter.FormatDate</c>: "yyyy" as is, "yyyy-MM[-dd]" as "Mar 2022", anything else as is.</summary>
    private static List<Piece> Date(string path, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return [];

        var trimmed = value.Trim();
        if (trimmed.Length == 4 && trimmed.All(char.IsAsciiDigit))
            return [new Piece(path, trimmed)];

        return DateTime.TryParseExact(trimmed, MonthFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? [new Piece(path, date.ToString("MMM yyyy", CultureInfo.InvariantCulture))]
            : Field(path, trimmed);
    }

    private static List<Piece> Highlights(string path, IReadOnlyList<string>? highlights) =>
        [.. Indexed(highlights).SelectMany(h => Field($"{path}[{h.Index}]", h.Value))];

    /// <summary>Non-blank values joined by ", ".</summary>
    private static List<Piece> List(string path, IReadOnlyList<string>? values) =>
        Joined(ListSeparator, [.. Indexed(values).Select(v => ($"{path}[{v.Index}]", (string?)v.Value))]);

    private static List<Piece> Joined(string separator, params (string Path, string? Value)[] values)
    {
        var pieces = new List<Piece>();
        foreach (var (path, value) in values)
        {
            var field = Field(path, value);
            if (field.Count == 0)
                continue;
            if (pieces.Count > 0)
                pieces.Add(Piece.Literal(separator));
            pieces.AddRange(field);
        }

        return pieces;
    }

    /// <summary>The field when it prints anything, otherwise nothing.</summary>
    private static List<Piece> Field(string path, string? value) =>
        VisibleLength(value) == 0 ? [] : [new Piece(path, value!)];

    private static IEnumerable<(T Item, int Index)> Items<T>(IReadOnlyList<T>? items) where T : class =>
        items?.Select((item, index) => (item, index)).Where(i => i.item is not null) ?? [];

    private static IEnumerable<(string Value, int Index)> Indexed(IReadOnlyList<string>? values) =>
        values?.Select((value, index) => (value, index)).Where(v => !string.IsNullOrWhiteSpace(v.value)) ?? [];
}
