using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using Xunit;

namespace CvAccelerator.Adaptation.Tests;

public sealed class InventionPromptTests
{
    private static readonly CvDocument Cv = new() { Basics = new CvBasics { Name = "Jane" } };

    [Fact]
    public async Task Nothing_allowed_gives_the_three_bans()
    {
        var prompt = await TestPrompts.Builder().BuildAsync(Request(null), null, CancellationToken.None);

        Assert.Contains("<!-- prompt: invention v2 -->\n## Invented content", prompt.Text);
        Assert.Contains("Do NOT add skills", prompt.Text);
        Assert.Contains("Do NOT invent or change metrics", prompt.Text);
        Assert.Contains("Do NOT invent achievements", prompt.Text);
        Assert.Contains("must come from the base CV.", prompt.Text);
        Assert.DoesNotContain("achievements.md", prompt.Text);
        Assert.DoesNotContain("{{", prompt.Text);
        Assert.Equal("adapt-cv v8 + invention v2", prompt.Version);
    }

    [Fact]
    public async Task Each_category_switches_its_own_rule()
    {
        var prompt = await TestPrompts.Builder().BuildAsync(
            Request(new InventionPolicy(Skills: true, Metrics: false, Achievements: true)), null, CancellationToken.None);

        Assert.Contains("You MAY add skills", prompt.Text);
        Assert.Contains("Do NOT invent or change metrics", prompt.Text);
        Assert.Contains("You MAY invent achievements", prompt.Text);
        Assert.DoesNotContain("Do NOT add skills", prompt.Text);
    }

    [Fact]
    public void Render_keeps_the_matching_branch_and_else_is_optional()
    {
        const string text = "a{{#if SKILLS}}S{{else}}s{{/if}} b{{#if METRICS}}M{{/if}}";

        Assert.Equal("aS bM", InventionTemplate.Render(text, new InventionPolicy(true, true, false)));
        Assert.Equal("as b", InventionTemplate.Render(text, InventionPolicy.None));
    }

    [Theory]
    [InlineData("{{#if SKILLS}}x")]
    [InlineData("x{{/if}}")]
    [InlineData("{{else}}")]
    [InlineData("{{#if FOO}}x{{/if}}")]
    [InlineData("{{#if SKILLS}}{{#if METRICS}}x{{/if}}{{/if}}")]
    [InlineData("{{#if SKILLS}}a{{else}}b{{else}}c{{/if}}")]
    public void Validate_rejects_malformed_blocks(string text) =>
        Assert.NotNull(InventionTemplate.Validate(text));

    [Fact]
    public void Default_text_is_valid_and_listed()
    {
        var library = TestPrompts.Library();

        Assert.Null(InventionTemplate.Validate(library.Invention.DefaultText));
        Assert.Contains(library.Definitions, d => d.Id == "invention");
        Assert.Equal("invention v2", library.Invention.DefaultVersion);
    }

    private static AdaptationRequest Request(InventionPolicy? invention) =>
        new("We need C#", Cv, "fake", null, "model", Invention: invention);
}
