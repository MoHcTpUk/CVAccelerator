using CvAccelerator.Core.Rendering;

namespace CvAccelerator.Export.Pdf;

public interface IFitStrategy
{
    string Name { get; }

    /// <summary>Strategies run in ascending order ("aggressiveness").</summary>
    int Order { get; }

    /// <summary>Next, denser layout; <c>null</c> when the strategy is exhausted.</summary>
    LayoutOptions? Next(LayoutOptions current);
}

/// <summary>
/// A fixed sequence of target layouts. Each step only tightens values (Math.Min for every field, smaller is denser),
/// so the strategy never loosens what a previous strategy has done and never goes below its last step.
/// </summary>
public abstract class StepwiseFitStrategy : IFitStrategy
{
    public abstract string Name { get; }

    public abstract int Order { get; }

    protected abstract IReadOnlyList<Func<LayoutOptions, LayoutOptions>> Steps { get; }

    public LayoutOptions? Next(LayoutOptions current)
    {
        ArgumentNullException.ThrowIfNull(current);

        foreach (var step in Steps)
        {
            var candidate = step(current);
            if (candidate != current)
                return candidate;
        }

        return null;
    }
}

/// <summary>Order 1: name/section/paragraph/bullet spacing. Floors: skips ≥ 2pt, ParSkipRatio ≥ 0.2, BulletSep ≥ −4pt.</summary>
public sealed class CompactSpacingStrategy : StepwiseFitStrategy
{
    public override string Name => "compact-spacing";

    public override int Order => 1;

    protected override IReadOnlyList<Func<LayoutOptions, LayoutOptions>> Steps { get; } =
    [
        l => l with
        {
            SectionSkipPt = Math.Min(l.SectionSkipPt, 4m),
            SectionLineSkipPt = Math.Min(l.SectionLineSkipPt, 4m),
            NameSkipPt = Math.Min(l.NameSkipPt, 4m),
            ParSkipRatio = Math.Min(l.ParSkipRatio, 0.35m),
        },
        l => l with
        {
            SectionSkipPt = Math.Min(l.SectionSkipPt, 2m),
            SectionLineSkipPt = Math.Min(l.SectionLineSkipPt, 3m),
            ParSkipRatio = Math.Min(l.ParSkipRatio, 0.2m),
            BulletSepPt = Math.Min(l.BulletSepPt, -4m),
        },
    ];
}

/// <summary>Order 2: page margins 0.35in → 0.3in (floor ≈ 7.6 mm).</summary>
public sealed class ShrinkMarginsStrategy : StepwiseFitStrategy
{
    public override string Name => "shrink-margins";

    public override int Order => 2;

    protected override IReadOnlyList<Func<LayoutOptions, LayoutOptions>> Steps { get; } =
    [
        l => l with { MarginIn = Math.Min(l.MarginIn, 0.35m) },
        l => l with { MarginIn = Math.Min(l.MarginIn, 0.3m) },
    ];
}

/// <summary>Order 3: font 11 → 10.5 → 10pt, line spacing 1.2 at 10pt. Floors: 10pt, LineSpacing ≥ 1.15.</summary>
public sealed class ShrinkFontStrategy : StepwiseFitStrategy
{
    public override string Name => "shrink-font";

    public override int Order => 3;

    protected override IReadOnlyList<Func<LayoutOptions, LayoutOptions>> Steps { get; } =
    [
        l => l with { FontSizePt = Math.Min(l.FontSizePt, 10.5m) },
        l => l with { FontSizePt = Math.Min(l.FontSizePt, 10m), LineSpacing = Math.Min(l.LineSpacing, 1.2m) },
    ];
}
