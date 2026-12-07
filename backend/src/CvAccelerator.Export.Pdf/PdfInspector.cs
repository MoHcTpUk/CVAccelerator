using UglyToad.PdfPig;

namespace CvAccelerator.Export.Pdf;

/// <summary>Reads page count, page size and page fill of a PDF.</summary>
public interface IPdfInspector
{
    int GetPageCount(byte[] pdf);

    /// <summary>The first page is portrait A4 (595 × 842 pt ± 1 pt).</summary>
    bool IsA4(byte[] pdf);

    /// <summary>
    /// Share of the text area height of the first page taken by text: from the top margin down to the lowest baseline,
    /// divided by the text area height (page height minus <paramref name="marginIn"/> at the top and at the bottom).
    /// The baseline, not the glyph bottom, because TeX aligns the baseline of the last line with the bottom margin.
    /// Clamped to [0, 1]; 0 for a document without pages or text.
    /// </summary>
    double GetFill(byte[] pdf, decimal marginIn);
}

/// <summary><see cref="IPdfInspector"/> on PdfPig.</summary>
public sealed class PdfInspector : IPdfInspector
{
    public const double A4WidthPt = 595;
    public const double A4HeightPt = 842;
    public const double A4TolerancePt = 1;

    private const double PointsPerInch = 72;

    public int GetPageCount(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        using var document = PdfDocument.Open(pdf);
        return document.NumberOfPages;
    }

    public bool IsA4(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        using var document = PdfDocument.Open(pdf);
        if (document.NumberOfPages == 0)
            return false;

        var page = document.GetPage(1);
        return Math.Abs(page.Width - A4WidthPt) <= A4TolerancePt
            && Math.Abs(page.Height - A4HeightPt) <= A4TolerancePt;
    }

    public double GetFill(byte[] pdf, decimal marginIn)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        using var document = PdfDocument.Open(pdf);
        if (document.NumberOfPages == 0)
            return 0;

        var page = document.GetPage(1);
        var baselines = page.Letters
            .Where(l => !string.IsNullOrWhiteSpace(l.Value))
            .Select(l => l.StartBaseLine.Y)
            .ToList();
        if (baselines.Count == 0)
            return 0;

        var margin = (double)marginIn * PointsPerInch;
        var top = page.Height - margin;
        var height = page.Height - 2 * margin;
        if (height <= 0)
            return 0;

        return Math.Clamp((top - baselines.Min()) / height, 0, 1);
    }
}
