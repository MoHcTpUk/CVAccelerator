using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Writer;

namespace CvAccelerator.Export.Pdf.Tests;

internal static class TestPdf
{
    public static byte[] Create(int pages, PageSize size = PageSize.A4)
    {
        var builder = new PdfDocumentBuilder();
        for (var i = 0; i < pages; i++)
            builder.AddPage(size);

        return builder.Build();
    }
}
