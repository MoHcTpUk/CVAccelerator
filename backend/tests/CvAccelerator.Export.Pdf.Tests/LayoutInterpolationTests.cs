using CvAccelerator.Core.Rendering;
using Xunit;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class LayoutInterpolationTests
{
    private static readonly LayoutOptions Over = LayoutOptions.Default with
    {
        FontSizePt = 10.5m,
        MarginIn = 0.3m,
        SectionSkipPt = 2m,
        ParSkipRatio = 0.2m,
    };

    private static readonly LayoutOptions Fit = Over with { FontSizePt = 10m, LineSpacing = 1.2m };

    [Fact]
    public void Ends_are_the_given_layouts()
    {
        Assert.Equal(Over, LayoutInterpolation.Lerp(Over, Fit, 0));
        Assert.Equal(Fit, LayoutInterpolation.Lerp(Over, Fit, 1));
    }

    [Fact]
    public void Middle_is_linear()
    {
        var middle = LayoutInterpolation.Lerp(Over, Fit, 0.5);

        Assert.Equal(10.25m, middle.FontSizePt);
        Assert.Equal(1.22m, middle.LineSpacing);
        Assert.Equal(0.3m, middle.MarginIn);
        Assert.Equal(2m, middle.SectionSkipPt);
    }

    [Fact]
    public void Values_are_rounded_to_their_steps()
    {
        // t = 0.25: font 10.375 → 10.4 (0.05pt), line spacing 1.23; margins 0.4 → 0.3 at 0.25: 0.375 → 0.38 (0.01in).
        var layout = LayoutInterpolation.Lerp(Over with { MarginIn = 0.4m }, Fit, 0.25);

        Assert.Equal(10.4m, layout.FontSizePt);
        Assert.Equal(1.23m, layout.LineSpacing);
        Assert.Equal(0.38m, layout.MarginIn);
    }

    [Fact]
    public void Justification_is_off()
    {
        var layout = LayoutInterpolation.Lerp(Over with { FlushBottom = true }, Fit with { FlushBottom = true }, 0.5);

        Assert.False(layout.FlushBottom);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    public void T_outside_the_unit_interval_is_rejected(double t) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => LayoutInterpolation.Lerp(Over, Fit, t));
}
