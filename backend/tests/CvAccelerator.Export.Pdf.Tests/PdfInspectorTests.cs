using UglyToad.PdfPig.Content;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class PdfInspectorTests
{
    private readonly PdfInspector _inspector = new();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void GetPageCount_ReturnsNumberOfPages(int pages)
    {
        _inspector.GetPageCount(TestPdf.Create(pages)).ShouldBe(pages);
    }

    [Fact]
    public void IsA4_TrueForA4()
    {
        _inspector.IsA4(TestPdf.Create(1)).ShouldBeTrue();
    }

    [Theory]
    [InlineData(PageSize.Letter)]
    [InlineData(PageSize.A5)]
    public void IsA4_FalseForOtherSizes(PageSize size)
    {
        _inspector.IsA4(TestPdf.Create(1, size)).ShouldBeFalse();
    }
}
