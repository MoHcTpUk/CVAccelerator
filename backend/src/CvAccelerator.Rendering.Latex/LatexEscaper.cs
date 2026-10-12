using System.Globalization;
using System.Text;

namespace CvAccelerator.Rendering.Latex;

/// <summary>
/// Escapes CV data for LaTeX (XeTeX, TU encoding). Every value that reaches the template goes through here.
/// </summary>
public static class LatexEscaper
{
    private const string UrlSafeCharacters = "-./:?=+@!*'(),;";
    private const string UrlBackslashedCharacters = "_~&#%";

    /// <summary>
    /// Escapes plain text in a single pass: LaTeX specials are escaped, "--" ligatures are broken,
    /// whitespace runs collapse into one space, control characters are dropped.
    /// </summary>
    public static string EscapeText(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "";

        var builder = new StringBuilder(value.Length + 16);
        var pendingSpace = false;

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];

            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (char.GetUnicodeCategory(c) == UnicodeCategory.Control)
                continue;

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            switch (c)
            {
                case '\\':
                    builder.Append(@"\textbackslash{}");
                    break;
                case '{' or '}' or '&' or '%' or '$' or '#' or '_':
                    builder.Append('\\').Append(c);
                    break;
                case '~':
                    builder.Append(@"\textasciitilde{}");
                    break;
                case '^':
                    builder.Append(@"\textasciicircum{}");
                    break;
                case '-' when i + 1 < value.Length && value[i + 1] == '-':
                    builder.Append("-{}");
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Escapes a URL for the first argument of \href (also inside macro arguments such as \address):
    /// URL-safe ASCII as is, <c>_ ~ &amp; # %</c> with a backslash, everything else percent-encoded as UTF-8
    /// (the percent sign itself written as <c>\%</c>).
    /// </summary>
    public static string EscapeUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);

        var builder = new StringBuilder(url.Length + 16);
        Span<byte> bytes = stackalloc byte[4];

        for (var i = 0; i < url.Length; i++)
        {
            var c = url[i];

            if (char.IsAsciiLetterOrDigit(c) || UrlSafeCharacters.Contains(c, StringComparison.Ordinal))
            {
                builder.Append(c);
                continue;
            }

            if (UrlBackslashedCharacters.Contains(c, StringComparison.Ordinal))
            {
                builder.Append('\\').Append(c);
                continue;
            }

            var length = char.IsHighSurrogate(c) && i + 1 < url.Length && char.IsLowSurrogate(url[i + 1])
                ? Encoding.UTF8.GetBytes(url.AsSpan(i++, 2), bytes)
                : Encoding.UTF8.GetBytes(url.AsSpan(i, 1), bytes);

            foreach (var b in bytes[..length])
                builder.Append(@"\%").Append(b.ToString("X2", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    /// <summary>Short display form of a URL: no scheme, no "www.", no trailing slash; escaped as text.</summary>
    public static string UrlDisplayText(string url)
    {
        ArgumentNullException.ThrowIfNull(url);

        var display = url.Trim();

        var schemeEnd = display.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd >= 0)
            display = display[(schemeEnd + 3)..];

        if (display.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            display = display[4..];

        display = display.TrimEnd('/');

        return EscapeText(display);
    }
}
