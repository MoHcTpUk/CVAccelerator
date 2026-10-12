using System.Globalization;
using System.Text;
using CvAccelerator.Core.Cv;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>
/// Builds "cv-&lt;company slug&gt;-&lt;yyyy-MM-dd&gt;.pdf" (local date), or "cv-&lt;date&gt;.pdf" without a company;
/// other step results get the same name with their own extension.
/// </summary>
public sealed class PdfFileNameBuilder(TimeProvider timeProvider)
{
    public const int MaxSlugLength = 40;

    public string Build(CvDocument? cv) => Build(cv, ".pdf");

    /// <param name="extension">With the leading dot, e.g. ".tex".</param>
    public string Build(CvDocument? cv, string extension)
    {
        var date = timeProvider.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var slug = Slugify(cv?.Meta?.TargetCompany);
        return slug.Length == 0 ? $"cv-{date}{extension}" : $"cv-{slug}-{date}{extension}";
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
