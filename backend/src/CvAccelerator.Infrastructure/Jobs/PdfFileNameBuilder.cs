using System.Buffers;
using System.Globalization;
using System.Text;
using CvAccelerator.Core.Cv;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>
/// Names the PDF "&lt;basics.name&gt;_CV.pdf" (spaces → "_"). Other step results, and the PDF of a CV without a name,
/// get "cv-&lt;company slug&gt;-&lt;yyyy-MM-dd&gt;" (local date), or "cv-&lt;date&gt;" without a company, with their own extension.
/// </summary>
public sealed class PdfFileNameBuilder(TimeProvider timeProvider)
{
    public const int MaxSlugLength = 40;

    // Not allowed in file names on Windows; removed so the name works on any OS.
    private static readonly SearchValues<char> InvalidFileNameChars = SearchValues.Create("<>:\"/\\|?*");

    public string Build(CvDocument? cv)
    {
        var name = FileNamePart(cv?.Basics?.Name);
        return name.Length == 0 ? Build(cv, ".pdf") : $"{name}_CV.pdf";
    }

    /// <param name="extension">With the leading dot, e.g. ".tex".</param>
    public string Build(CvDocument? cv, string extension)
    {
        var date = timeProvider.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var slug = Slugify(cv?.Meta?.TargetCompany);
        return slug.Length == 0 ? $"cv-{date}{extension}" : $"cv-{slug}-{date}{extension}";
    }

    /// <summary>Whitespace runs → "_", characters not allowed in file names removed, no leading or trailing "." or "_".</summary>
    public static string FileNamePart(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";

        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                if (builder.Length > 0 && builder[^1] != '_')
                    builder.Append('_');
            }
            else if (!char.IsControl(c) && !InvalidFileNameChars.Contains(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Trim('.', '_');
    }

    /// <summary>Lower case; Unicode letters and digits kept, everything else → "-", collapsed and trimmed; ≤ 40 chars.</summary>
    public static string Slugify(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";

        var builder = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                builder.Append(Rune.ToLowerInvariant(rune).ToString());
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length > MaxSlugLength)
        {
            var cut = MaxSlugLength;
            // Do not split a surrogate pair.
            if (char.IsHighSurrogate(slug[cut - 1]))
                cut--;
            slug = slug[..cut].TrimEnd('-');
        }

        return slug;
    }
}
