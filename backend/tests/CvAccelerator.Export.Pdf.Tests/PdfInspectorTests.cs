using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class PdfInspectorTests
{
    // Margin 0.5in = 36pt: text area from y = 806 (top) down to y = 36 (bottom), height 770pt.
    private const decimal MarginIn = 0.5m;
    private const double Top = 842 - 36;
    private const double Height = 842 - 72;

    private readonly PdfInspector _inspector = new();

    [Fact]
    public void Fill_is_one_when_the_last_baseline_is_on_the_bottom_margin()
    {
        var pdf = Pdf(Top - 10, 36);

        Assert.Equal(1.0, _inspector.GetFill(pdf, MarginIn), 3);
    }

    [Fact]
    public void Fill_is_half_when_the_last_baseline_is_in_the_middle_of_the_text_area()
    {
        var pdf = Pdf(Top - 10, Top - Height / 2);

        Assert.Equal(0.5, _inspector.GetFill(pdf, MarginIn), 3);
    }

    [Fact]
    public void Fill_is_clamped_to_one_when_text_goes_below_the_margin()
    {
        var pdf = Pdf(Top - 10, 20);

        Assert.Equal(1.0, _inspector.GetFill(pdf, MarginIn), 3);
    }

    [Fact]
    public void Fill_is_zero_for_a_page_without_text()
    {
        var pdf = Pdf();

        Assert.Equal(0, _inspector.GetFill(pdf, MarginIn));
    }

    [Fact]
    public void Fill_uses_the_first_page_only()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(PageSize.A4).AddText("First", 10, new PdfPoint(36, Top - Height / 2), font);
        builder.AddPage(PageSize.A4).AddText("Second", 10, new PdfPoint(36, 36), font);

        Assert.Equal(0.5, _inspector.GetFill(builder.Build(), MarginIn), 3);
    }

    [Fact]
    public void Page_count_and_A4_are_read()
    {
        var pdf = Pdf(Top - 10);

        Assert.Equal(1, _inspector.GetPageCount(pdf));
        Assert.True(_inspector.IsA4(pdf));
    }

    /// <summary>One A4 page with a line of text at each baseline y.</summary>
    private static byte[] Pdf(params double[] baselines)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        foreach (var y in baselines)
            page.AddText("Line of text", 10, new PdfPoint(36, y), font);

        return builder.Build();
    }
}
