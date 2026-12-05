using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Scoring;
using Xunit;

namespace CvAccelerator.Adaptation.Tests;

public sealed class SkillSelectionPromptTests
{
    private const string SelectionHeading = "## Vacancy skills chosen by the candidate";

    private static readonly CvDocument Cv = new() { Basics = new CvBasics { Name = "Jane" } };

    private static readonly JobKeywords Keywords = new()
    {
        Role = "Backend Engineer",
        RequiredSkills = ["Terraform", "Kubernetes"],
        PreferredSkills = ["Kafka"],
    };

    [Fact]
    public async Task Forbidden_mode_lists_must_include_and_forbidden_after_invention()
    {
        var selection = new SkillSelection(["Terraform", "Kafka"], ["Kubernetes"], UnselectedAllowed: false);

        var prompt = await TestPrompts.Builder().BuildAsync(Request(), Keywords, selection, CancellationToken.None);

        var section = Section(prompt.Text);
        Assert.Contains("\"must_include\"", section);
        Assert.Contains("\"forbidden\"", section);
        Assert.DoesNotContain("\"secondary\"", section);
        Assert.Contains("\"Terraform\"", section);
        Assert.Contains("\"Kubernetes\"", section);
        Assert.Contains("\"role\": \"Backend Engineer\"", section);
        Assert.Contains("even if they are in the base CV:", section);
        Assert.DoesNotContain("achievements.md", prompt.Text);
        Assert.True(prompt.Text.IndexOf("## Invented content", StringComparison.Ordinal)
            < prompt.Text.IndexOf(SelectionHeading, StringComparison.Ordinal));
        Assert.DoesNotContain("## ATS keywords to cover", prompt.Text);
    }

    [Fact]
    public async Task Allowed_mode_lists_unselected_as_secondary()
    {
        var selection = new SkillSelection(["Terraform"], ["Kubernetes", "Kafka"], UnselectedAllowed: true);

        var prompt = await TestPrompts.Builder().BuildAsync(Request(), Keywords, selection, CancellationToken.None);

        var section = Section(prompt.Text);
        Assert.Contains("\"secondary\"", section);
        Assert.DoesNotContain("\"forbidden\"", section);
        Assert.Contains("only if space allows", section);
    }

    [Fact]
    public async Task Allowed_mode_still_forbids_excluded_terms()
    {
        var selection = new SkillSelection(["Terraform"], ["Kafka"], UnselectedAllowed: true) { Excluded = ["Kubernetes"] };

        var prompt = await TestPrompts.Builder().BuildAsync(Request(), Keywords, selection, CancellationToken.None);

        var section = Section(prompt.Text);
        Assert.Matches(@"""secondary"":\s*\[\s*""Kafka""\s*\]", section);
        Assert.Matches(@"""forbidden"":\s*\[\s*""Kubernetes""\s*\]", section);
        Assert.Contains("only if space allows", section);
        Assert.Contains("never mention these terms", section);
    }

    [Fact]
    public async Task Compression_with_allowed_unselected_still_forbids_excluded()
    {
        var selection = new SkillSelection(["Terraform"], ["Kafka"], UnselectedAllowed: true) { Excluded = ["Kubernetes"] };

        var prompt = await TestPrompts.Builder().BuildCompressAsync("vacancy", Cv, Keywords, selection, 4600, 4000, CancellationToken.None);

        var section = Section(prompt.Text);
        Assert.Matches(@"""forbidden"":\s*\[\s*""Kubernetes""\s*\]", section);
        Assert.DoesNotContain("Kafka", section);
    }

    [Fact]
    public async Task Unsafe_terms_are_dropped()
    {
        var selection = new SkillSelection(["Terraform", "bad`term"], ["line\nbreak"], UnselectedAllowed: false);

        var prompt = await TestPrompts.Builder().BuildAsync(Request(), Keywords, selection, CancellationToken.None);

        var section = Section(prompt.Text);
        Assert.DoesNotContain("bad`term", section);
        Assert.DoesNotContain("line", section);
        Assert.DoesNotContain("\"forbidden\"", section);
    }

    [Fact]
    public async Task Without_selection_the_prompt_does_not_change()
    {
        var builder = TestPrompts.Builder();

        var withNull = await builder.BuildAsync(Request(), Keywords, null, CancellationToken.None);
        var old = await builder.BuildAsync(Request(), Keywords, CancellationToken.None);

        Assert.Equal(old.Text, withNull.Text);
        Assert.Contains("## ATS keywords to cover", old.Text);
        Assert.DoesNotContain(SelectionHeading, old.Text);
    }

    [Fact]
    public async Task Compression_with_selection_keeps_selected_and_forbids_unselected()
    {
        var selection = new SkillSelection(["Terraform"], ["Kubernetes"], UnselectedAllowed: false);

        var prompt = await TestPrompts.Builder().BuildCompressAsync("vacancy", Cv, Keywords, selection, 4600, 4000, CancellationToken.None);

        var section = Section(prompt.Text);
        Assert.Matches("\"must_include\":\\s*\\[\\s*\"Terraform\"\\s*\\]", section);
        Assert.Matches("\"forbidden\":\\s*\\[\\s*\"Kubernetes\"\\s*\\]", section);
        Assert.Contains("never remove one", section);
        Assert.DoesNotContain("## Required skills to keep", prompt.Text);
    }

    [Fact]
    public async Task Compression_with_allowed_unselected_does_not_forbid_them()
    {
        var selection = new SkillSelection(["Terraform"], ["Kubernetes"], UnselectedAllowed: true);

        var prompt = await TestPrompts.Builder().BuildCompressAsync("vacancy", Cv, Keywords, selection, 4600, 4000, CancellationToken.None);

        Assert.DoesNotContain("Kubernetes", Section(prompt.Text));
    }

    [Fact]
    public async Task Refinement_with_selection_keeps_selected_and_forbids_unselected()
    {
        var selection = new SkillSelection(["Terraform"], ["Kubernetes"], UnselectedAllowed: false);

        var prompt = await TestPrompts.Builder().BuildRefineAsync(
            "vacancy", Cv, "shorter", onePage: true, selection, CancellationToken.None);

        var section = Section(prompt.Text);
        Assert.Contains("\"Terraform\"", section);
        Assert.Contains("\"forbidden\"", section);
    }

    private static string Section(string text)
    {
        var start = text.IndexOf(SelectionHeading, StringComparison.Ordinal);
        Assert.True(start >= 0, "The prompt has no skill selection section.");
        var next = text.IndexOf("\n## ", start + SelectionHeading.Length, StringComparison.Ordinal);
        return next < 0 ? text[start..] : text[start..next];
    }

    private static AdaptationRequest Request() =>
        new("We need Terraform", Cv, "fake", null, "model", ExtraPrompt: "Be brief");
}
