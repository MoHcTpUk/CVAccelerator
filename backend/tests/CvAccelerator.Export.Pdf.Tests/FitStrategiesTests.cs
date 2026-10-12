using CvAccelerator.Core.Rendering;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class FitStrategiesTests
{
    public static TheoryData<string> StrategyNames => ["compact-spacing", "shrink-margins", "shrink-font"];

    [Fact]
    public void Strategies_HaveDistinctAscendingOrder()
    {
        IFitStrategy[] strategies = [new CompactSpacingStrategy(), new ShrinkMarginsStrategy(), new ShrinkFontStrategy()];

        strategies.Select(s => s.Order).ShouldBe([1, 2, 3]);
        strategies.Select(s => s.Name).ShouldBe(["compact-spacing", "shrink-margins", "shrink-font"]);
    }

    [Theory]
    [MemberData(nameof(StrategyNames))]
    public void Sequence_FromDefault_IsMonotonicAndEndsWithNull(string name)
    {
        var sequence = Run(Create(name), LayoutOptions.Default);

        sequence.Count.ShouldBeGreaterThan(0);
        var previous = LayoutOptions.Default;
        foreach (var layout in sequence)
        {
            layout.ShouldNotBe(previous);
            IsDenserOrEqual(layout, previous).ShouldBeTrue($"{OnePageFitter.FormatLayout(layout)} vs {OnePageFitter.FormatLayout(previous)}");
            previous = layout;
        }
    }

    [Fact]
    public void CompactSpacing_FollowsPlannedSteps()
    {
        var sequence = Run(new CompactSpacingStrategy(), LayoutOptions.Default);

        sequence.Count.ShouldBe(2);
        sequence[0].ShouldBe(LayoutOptions.Default with
        {
            SectionSkipPt = 4m, SectionLineSkipPt = 4m, NameSkipPt = 4m, ParSkipRatio = 0.35m,
        });
        sequence[1].ShouldBe(sequence[0] with
        {
            SectionSkipPt = 2m, SectionLineSkipPt = 3m, ParSkipRatio = 0.2m, BulletSepPt = -4m,
        });
    }

    [Fact]
    public void ShrinkMargins_FollowsPlannedSteps()
    {
        Run(new ShrinkMarginsStrategy(), LayoutOptions.Default).Select(l => l.MarginIn).ShouldBe([0.35m, 0.3m]);
    }

    [Fact]
    public void ShrinkFont_FollowsPlannedSteps()
    {
        var sequence = Run(new ShrinkFontStrategy(), LayoutOptions.Default);

        sequence.Select(l => l.FontSizePt).ShouldBe([10.5m, 10m]);
        sequence.Select(l => l.LineSpacing).ShouldBe([1.24m, 1.2m]);
    }

    [Fact]
    public void FullChain_StaysWithinReadabilityFloors()
    {
        var current = LayoutOptions.Default;
        foreach (var strategy in new IFitStrategy[] { new CompactSpacingStrategy(), new ShrinkMarginsStrategy(), new ShrinkFontStrategy() })
        {
            foreach (var layout in Run(strategy, current))
            {
                layout.SectionSkipPt.ShouldBeGreaterThanOrEqualTo(2m);
                layout.SectionLineSkipPt.ShouldBeGreaterThanOrEqualTo(2m);
                layout.NameSkipPt.ShouldBeGreaterThanOrEqualTo(2m);
                layout.ParSkipRatio.ShouldBeGreaterThanOrEqualTo(0.2m);
                layout.BulletSepPt.ShouldBeGreaterThanOrEqualTo(-4m);
                layout.MarginIn.ShouldBeGreaterThanOrEqualTo(0.3m);
                layout.FontSizePt.ShouldBeGreaterThanOrEqualTo(10m);
                layout.LineSpacing.ShouldBeGreaterThanOrEqualTo(1.15m);
                current = layout;
            }
        }

        current.ShouldBe(new LayoutOptions
        {
            FontSizePt = 10m, LineSpacing = 1.2m, MarginIn = 0.3m, NameSkipPt = 4m, SectionSkipPt = 2m,
            SectionLineSkipPt = 3m, ParSkipRatio = 0.2m, BulletSepPt = -4m,
        });
    }

    [Theory]
    [MemberData(nameof(StrategyNames))]
    public void Next_AtOrBelowFloor_ReturnsNull(string name)
    {
        var dense = new LayoutOptions
        {
            FontSizePt = 9m, LineSpacing = 1.1m, MarginIn = 0.2m, NameSkipPt = 1m, SectionSkipPt = 1m,
            SectionLineSkipPt = 1m, ParSkipRatio = 0.1m, BulletSepPt = -5m,
        };

        Create(name).Next(dense).ShouldBeNull();
    }

    [Fact]
    public void Next_NeverLoosensValues()
    {
        var start = LayoutOptions.Default with { MarginIn = 0.32m, SectionSkipPt = 3m };

        var margins = new ShrinkMarginsStrategy().Next(start);
        var spacing = new CompactSpacingStrategy().Next(start);

        margins.ShouldNotBeNull();
        margins.MarginIn.ShouldBe(0.3m);
        spacing.ShouldNotBeNull();
        spacing.SectionSkipPt.ShouldBe(3m);
    }

    private static IFitStrategy Create(string name) => name switch
    {
        "compact-spacing" => new CompactSpacingStrategy(),
        "shrink-margins" => new ShrinkMarginsStrategy(),
        "shrink-font" => new ShrinkFontStrategy(),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static List<LayoutOptions> Run(IFitStrategy strategy, LayoutOptions start)
    {
        var result = new List<LayoutOptions>();
        for (var current = strategy.Next(start); current is not null; current = strategy.Next(current))
        {
            result.Add(current);
            result.Count.ShouldBeLessThan(20, "Strategy never returns null");
        }

        return result;
    }

    private static bool IsDenserOrEqual(LayoutOptions a, LayoutOptions b) =>
        a.FontSizePt <= b.FontSizePt && a.LineSpacing <= b.LineSpacing && a.MarginIn <= b.MarginIn
        && a.NameSkipPt <= b.NameSkipPt && a.AddressSkipPt <= b.AddressSkipPt && a.SectionSkipPt <= b.SectionSkipPt
        && a.SectionLineSkipPt <= b.SectionLineSkipPt && a.ParSkipRatio <= b.ParSkipRatio
        && a.BulletSepPt <= b.BulletSepPt && a.JobSkipPt <= b.JobSkipPt;
}
