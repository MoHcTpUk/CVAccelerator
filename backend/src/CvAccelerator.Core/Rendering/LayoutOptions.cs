namespace CvAccelerator.Core.Rendering;

/// <summary>
/// Layout parameters passed to the LaTeX template. Defaults reproduce the reference template
/// (cv_template/resume_faangpath.tex); fit-to-one-page produces denser variants.
/// </summary>
public sealed record LayoutOptions
{
    /// <summary>Base font size; fit: 11 → 10.5 → 10.</summary>
    public decimal FontSizePt { get; init; } = 11m;

    /// <summary>baselineskip = FontSizePt × LineSpacing (11pt → 13.64pt ≈ article 11pt).</summary>
    public decimal LineSpacing { get; init; } = 1.24m;

    /// <summary>Page margin on all sides.</summary>
    public decimal MarginIn { get; init; } = 0.4m;

    /// <summary>Space after the name (≈ \medskip).</summary>
    public decimal NameSkipPt { get; init; } = 6m;

    /// <summary>Space after each address line (≈ \smallskip).</summary>
    public decimal AddressSkipPt { get; init; } = 3m;

    /// <summary>Space before each section.</summary>
    public decimal SectionSkipPt { get; init; } = 6m;

    /// <summary>Space between the section title and its rule.</summary>
    public decimal SectionLineSkipPt { get; init; } = 6m;

    /// <summary>\parskip = ratio × baselineskip (as in the parskip package).</summary>
    public decimal ParSkipRatio { get; init; } = 0.5m;

    /// <summary>\itemsep inside bullet lists.</summary>
    public decimal BulletSepPt { get; init; } = -3m;

    /// <summary>Extra space after each bullet list.</summary>
    public decimal JobSkipPt { get; init; } = 0m;

    /// <summary>
    /// Vertical justification: the stretchable spacing (section skips, paragraph and bullet spacing) is stretched so
    /// that the last line sits on the bottom margin. Off — spacing keeps its natural size and the rest of the page
    /// stays empty. Fit-to-one-page turns it on only when the natural layout already fills most of the page.
    /// </summary>
    public bool FlushBottom { get; init; }

    public decimal BaselineSkipPt => FontSizePt * LineSpacing;

    public decimal ParSkipPt => ParSkipRatio * BaselineSkipPt;

    public static LayoutOptions Default { get; } = new();
}
