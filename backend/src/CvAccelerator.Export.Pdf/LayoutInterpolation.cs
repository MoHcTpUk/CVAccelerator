using CvAccelerator.Core.Rendering;

namespace CvAccelerator.Export.Pdf;

/// <summary>
/// Layouts between two layouts of the fit ladder. Every value is rounded to a fixed step, so that close layouts become
/// equal (the refining stops on a repeat) and the rendered LaTeX (two decimals) matches the layout exactly.
/// </summary>
public static class LayoutInterpolation
{
    private const decimal FontStepPt = 0.05m;
    private const decimal LineSpacingStep = 0.01m;
    private const decimal MarginStepIn = 0.01m;
    private const decimal SkipStepPt = 0.1m;
    private const decimal RatioStep = 0.01m;

    /// <summary>
    /// <paramref name="from"/> at <paramref name="t"/> = 0, <paramref name="to"/> at <paramref name="t"/> = 1, linear in
    /// between. <see cref="LayoutOptions.FlushBottom"/> is always off.
    /// </summary>
    public static LayoutOptions Lerp(LayoutOptions from, LayoutOptions to, double t)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentOutOfRangeException.ThrowIfLessThan(t, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(t, 1);

        var k = (decimal)t;

        return new LayoutOptions
        {
            FontSizePt = Mix(from.FontSizePt, to.FontSizePt, k, FontStepPt),
            LineSpacing = Mix(from.LineSpacing, to.LineSpacing, k, LineSpacingStep),
            MarginIn = Mix(from.MarginIn, to.MarginIn, k, MarginStepIn),
            NameSkipPt = Mix(from.NameSkipPt, to.NameSkipPt, k, SkipStepPt),
            AddressSkipPt = Mix(from.AddressSkipPt, to.AddressSkipPt, k, SkipStepPt),
            SectionSkipPt = Mix(from.SectionSkipPt, to.SectionSkipPt, k, SkipStepPt),
            SectionLineSkipPt = Mix(from.SectionLineSkipPt, to.SectionLineSkipPt, k, SkipStepPt),
            ParSkipRatio = Mix(from.ParSkipRatio, to.ParSkipRatio, k, RatioStep),
            BulletSepPt = Mix(from.BulletSepPt, to.BulletSepPt, k, SkipStepPt),
            JobSkipPt = Mix(from.JobSkipPt, to.JobSkipPt, k, SkipStepPt),
            FlushBottom = false,
        };
    }

    private static decimal Mix(decimal from, decimal to, decimal t, decimal step)
    {
        var value = from + (to - from) * t;
        return Math.Round(value / step, MidpointRounding.AwayFromZero) * step;
    }
}
