using System.Globalization;

namespace CvAccelerator.Rendering.Latex;

/// <summary>
/// Formats JSON Resume dates as escaped LaTeX in a single format (an ATS requirement):
/// "2013", "Mar 2022", "Mar 2022 -- Present". Month names are always English.
/// </summary>
public static class DateRangeFormatter
{
    public const string Present = "Present";

    // "--" is assembled here on purpose: TeX turns it into an en dash.
    private const string Separator = " -- ";

    private static readonly string[] MonthFormats = ["yyyy-MM", "yyyy-MM-dd"];

    public static string Format(string? start, string? end)
    {
        var from = FormatDate(start);
        var to = FormatDate(end);

        return (from, to) switch
        {
            ("", "") => "",
            ("", _) => to,
            (_, "") => from + Separator + Present,
            _ => from + Separator + to,
        };
    }

    /// <summary>
    /// "yyyy" → "2013"; "yyyy-MM" or "yyyy-MM-dd" → "Mar 2022"; anything else is returned as is (escaped).
    /// </summary>
    public static string FormatDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";

        var trimmed = value.Trim();

        if (trimmed.Length == 4 && trimmed.All(char.IsAsciiDigit))
            return trimmed;

        if (DateTime.TryParseExact(trimmed, MonthFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date.ToString("MMM yyyy", CultureInfo.InvariantCulture);

        return LatexEscaper.EscapeText(trimmed);
    }
}
