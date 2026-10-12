using UglyToad.PdfPig;

namespace CvAccelerator.Export.Pdf;

/// <summary>Reads page count and page size of a PDF (PdfPig).</summary>
public sealed class PdfInspector
{
    public const double A4WidthPt = 595;
    public const double A4HeightPt = 842;
    public const double A4TolerancePt = 1;

    public int GetPageCount(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        using var document = PdfDocument.Open(pdf);
        return document.NumberOfPages;
    }

    /// <summary>The first page is portrait A4 (595 × 842 pt ± 1 pt).</summary>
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
}
