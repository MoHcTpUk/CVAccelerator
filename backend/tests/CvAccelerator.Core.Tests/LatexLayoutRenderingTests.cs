using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Rendering;
using CvAccelerator.Rendering.Latex;
using Microsoft.Extensions.Options;
using Xunit;

namespace CvAccelerator.Core.Tests;

public sealed class LatexLayoutRenderingTests
{
    private const string EndDocumentJustification = @"\AtEndDocument{\vspace{0pt plus -1fil}}";

    private static readonly CvDocument Cv = new() { Basics = new CvBasics { Name = "Jane Doe", Summary = "Engineer." } };

    [Fact]
    public void Spacing_is_rigid_without_justification()
    {
        // Stretch would move page breaks of a multi-page CV even under \raggedbottom.
        var layout = new CvTemplateModelBuilder().Build(Cv, LayoutOptions.Default).Layout;

        Assert.Equal("6pt", layout.SectionSkip);
        Assert.Equal("6pt", layout.SectionLineSkip);
        Assert.Equal("6.82pt", layout.ParSkip);
        Assert.Equal("-3pt", layout.BulletSep);
        Assert.Equal("0pt", layout.JobSkip);
        Assert.False(layout.FlushBottom);
    }

    [Fact]
    public void Spacing_is_stretchable_glue_with_justification()
    {
        var layout = new CvTemplateModelBuilder().Build(Cv, LayoutOptions.Default with { FlushBottom = true }).Layout;

        // Section skips 6pt (+50%), parskip 0.5 × 13.64pt (+0.15 × 13.64pt), bullets −3pt (+1pt).
        Assert.Equal("6pt plus 3pt", layout.SectionSkip);
        Assert.Equal("6pt plus 3pt", layout.SectionLineSkip);
        Assert.Equal("6.82pt plus 2.05pt", layout.ParSkip);
        Assert.Equal("-3pt plus 1pt", layout.BulletSep);
        Assert.Equal("0pt", layout.JobSkip);
        Assert.True(layout.FlushBottom);
    }

    [Fact]
    public void Small_section_skips_keep_a_minimum_stretch()
    {
        var layout = new CvTemplateModelBuilder()
            .Build(Cv, LayoutOptions.Default with { SectionSkipPt = 2m, FlushBottom = true })
            .Layout;

        Assert.Equal("2pt plus 2pt", layout.SectionSkip);
    }

    [Fact]
    public void Ragged_bottom_by_default()
    {
        var lines = Lines(Render(LayoutOptions.Default));

        Assert.Contains(@"\raggedbottom", lines);
        Assert.DoesNotContain(@"\flushbottom", lines);
        Assert.DoesNotContain(EndDocumentJustification, lines);
        Assert.Contains(@"\setlength{\resumesectionskip}{6pt}", lines);
    }

    [Fact]
    public void Flush_bottom_justifies_the_last_page()
    {
        var lines = Lines(Render(LayoutOptions.Default with { FlushBottom = true }));

        Assert.Contains(@"\flushbottom", lines);
        Assert.Contains(EndDocumentJustification, lines);
        Assert.DoesNotContain(@"\raggedbottom", lines);
        Assert.Contains(@"\setlength{\resumesectionskip}{6pt plus 3pt}", lines);
    }

    /// <summary>Non-empty source lines without comments.</summary>
    private static string[] Lines(string source) =>
        [.. source.Split('\n').Select(l => l.Split('%')[0].Trim()).Where(l => l.Length > 0)];

    private static string Render(LayoutOptions layout)
    {
        var renderer = new ScribanLatexRenderer(Options.Create(new LatexOptions()), new CvTemplateModelBuilder());
        return renderer.Render(Cv, layout).Source;
    }
}
