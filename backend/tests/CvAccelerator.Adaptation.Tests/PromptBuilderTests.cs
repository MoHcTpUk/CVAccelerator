using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Scoring;
using Xunit;

namespace CvAccelerator.Adaptation.Tests;

public sealed class PromptBuilderTests
{
    private static readonly CvDocument Cv = new() { Basics = new CvBasics { Name = "Jane" } };

    [Fact]
    public async Task Extract_keywords_prompt_attaches_the_vacancy_and_the_base_cv()
    {
        var prompt = await TestPrompts.Builder().BuildExtractKeywordsAsync("We need Go", Cv, CancellationToken.None);

        Assert.Equal([PromptBuilder.VacancyFileName, PromptBuilder.BaseCvFileName], prompt.Attachments.Select(a => a.FileName));
        Assert.Contains("Jane", prompt.Attachments[1].Content);
        Assert.StartsWith("<!-- prompt: extract-job-keywords v2 -->", prompt.Text);
        Assert.Contains(PromptBuilder.BaseCvFileName, prompt.Text);
        Assert.Contains("in_cv", prompt.Text);
        Assert.DoesNotContain("{{", prompt.Text);
    }

    [Fact]
    public async Task Adapt_prompt_with_one_page_has_the_char_limit()
    {
        var prompt = await TestPrompts.Builder(3500).BuildAsync(Request(onePage: true), null, CancellationToken.None);

        Assert.Contains("ONE A4 page", prompt.Text);
        Assert.Contains("at most 3500 characters of visible text", prompt.Text);
        Assert.DoesNotContain("10%", prompt.Text);
    }

    [Fact]
    public async Task Adapt_prompt_without_one_page_has_no_limit()
    {
        var keywords = new JobKeywords { RequiredSkills = ["C#"] };
        var prompt = await TestPrompts.Builder(3500).BuildAsync(Request(onePage: false), keywords, CancellationToken.None);

        Assert.DoesNotContain("A4", prompt.Text);
        Assert.DoesNotContain("3500", prompt.Text);
        Assert.DoesNotContain("10%", prompt.Text);
        Assert.DoesNotContain("one-page", prompt.Text);
    }

    [Fact]
    public async Task Refine_prompt_with_one_page_has_the_char_limit()
    {
        var prompt = await TestPrompts.Builder(3500).BuildRefineAsync("vacancy", Cv, "shorter", onePage: true, CancellationToken.None);

        Assert.Contains("at most 3500 characters of visible text", prompt.Text);
        Assert.DoesNotContain("10%", prompt.Text);
    }

    [Fact]
    public async Task Refine_prompt_without_one_page_has_no_limit()
    {
        var prompt = await TestPrompts.Builder(3500).BuildRefineAsync("vacancy", Cv, "shorter", onePage: false, CancellationToken.None);

        Assert.DoesNotContain("A4", prompt.Text);
        Assert.DoesNotContain("3500", prompt.Text);
        Assert.DoesNotContain("10%", prompt.Text);
    }

    [Fact]
    public async Task Default_limit_is_used_without_options()
    {
        var prompt = await new Prompts.PromptBuilder(TestPrompts.Library()).BuildAsync(Request(onePage: true), null, CancellationToken.None);

        Assert.Contains("at most 4000 characters", prompt.Text);
    }

    [Fact]
    public async Task Adapt_and_refine_get_no_achievements_file()
    {
        var builder = TestPrompts.Builder();

        var adapt = await builder.BuildAsync(Request(onePage: false), null, CancellationToken.None);
        var refine = await builder.BuildRefineAsync("vacancy", Cv, "shorter", onePage: false, CancellationToken.None);

        Assert.Equal(["vacancy.txt", "base-cv.json"], adapt.Attachments.Select(a => a.FileName));
        Assert.Equal(["vacancy.txt", "current-cv.json", "instructions.txt"], refine.Attachments.Select(a => a.FileName));
        foreach (var prompt in new[] { adapt, refine })
        {
            Assert.DoesNotContain("{{ACHIEVEMENTS_FILE}}", prompt.Text);
            Assert.DoesNotContain("achievements.md", prompt.Text);
        }
    }

    [Fact]
    public void No_prompt_offers_the_achievements_placeholder()
    {
        Assert.All(
            TestPrompts.Library().Definitions,
            d => Assert.DoesNotContain(d.Placeholders, p => p.Name == "{{ACHIEVEMENTS_FILE}}"));
    }

    [Fact]
    public async Task Saved_edits_with_the_old_placeholder_get_the_cv_file()
    {
        var texts = new Texts(new Dictionary<string, string>
        {
            ["prompt:adapt-cv"] = "Adapt using `{{ACHIEVEMENTS_FILE}}` and `{{BASE_CV_FILE}}`.",
            ["prompt:invention"] = "Facts come from the base CV or `{{ACHIEVEMENTS_FILE}}`.",
            ["prompt:refine-cv"] = "Refine using `{{ACHIEVEMENTS_FILE}}`.",
        });
        var builder = new Prompts.PromptBuilder(new Prompts.PromptLibrary(texts));

        var adapt = await builder.BuildAsync(Request(onePage: false), null, CancellationToken.None);
        var refine = await builder.BuildRefineAsync("vacancy", Cv, "shorter", onePage: false, CancellationToken.None);

        Assert.DoesNotContain("{{ACHIEVEMENTS_FILE}}", adapt.Text);
        Assert.Contains("Adapt using `base-cv.json` and `base-cv.json`.", adapt.Text);
        Assert.Contains("Facts come from the base CV or `base-cv.json`.", adapt.Text);
        Assert.DoesNotContain("{{ACHIEVEMENTS_FILE}}", refine.Text);
        Assert.Contains("Refine using `current-cv.json`.", refine.Text);
    }

    private static AdaptationRequest Request(bool onePage) =>
        new("We need C#", Cv, "fake", null, "model", OnePage: onePage);

    private sealed class Texts(Dictionary<string, string> texts) : Core.UserTexts.IUserTextStore
    {
        public Task<string?> GetAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(texts.TryGetValue(key, out var text) ? text : null);

        public Task SaveAsync(string key, string text, CancellationToken ct = default) => Task.CompletedTask;

        public Task<bool> DeleteAsync(string key, CancellationToken ct = default) => Task.FromResult(false);
    }
}

public sealed class CompressPromptTests
{
    private static readonly CvDocument Cv = new() { Basics = new CvBasics { Name = "Jane", Summary = "Developer" } };

    [Fact]
    public async Task Prompt_has_the_order_of_cuts_and_the_numbers()
    {
        var prompt = await TestPrompts.Builder().BuildCompressAsync("vacancy", Cv, null, 4600, 4000, CancellationToken.None);

        Assert.StartsWith("<!-- prompt: compress-cv v1 -->", prompt.Text);
        Assert.True(prompt.Text.IndexOf("**Skills.**", StringComparison.Ordinal)
            < prompt.Text.IndexOf("**Highlights**", StringComparison.Ordinal));
        Assert.Contains("Current length: 4600", prompt.Text);
        Assert.Contains("Limit: 4000", prompt.Text);
        Assert.Contains("Cut at least 600 characters", prompt.Text);
        Assert.Contains("`current-cv.json`", prompt.Text);
        Assert.DoesNotContain("{{", prompt.Text);
        Assert.Equal(PromptBuilderNames.CompressedCv, prompt.OutputFileName);
        Assert.Equal(["current-cv.json", "vacancy.txt"], prompt.Attachments.Select(a => a.FileName));
    }

    [Fact]
    public async Task Required_skills_go_in_as_data_and_unsafe_ones_are_dropped()
    {
        var keywords = new JobKeywords
        {
            RequiredSkills = ["C#", "Kubernetes", "bad`term", "line\nbreak", "  "],
            PreferredSkills = ["Go"],
        };

        var prompt = await TestPrompts.Builder().BuildCompressAsync("vacancy", Cv, keywords, 4600, 4000, CancellationToken.None);

        Assert.Contains("## Required skills to keep", prompt.Text);
        Assert.Contains("\"C#\"", prompt.Text);
        Assert.Contains("\"Kubernetes\"", prompt.Text);
        Assert.DoesNotContain("bad`term", prompt.Text);
        Assert.DoesNotContain("line", prompt.Text.Split("## Required skills to keep")[1]);
        Assert.DoesNotContain("\"Go\"", prompt.Text);
    }

    [Fact]
    public async Task No_required_skills_section_without_terms()
    {
        var prompt = await TestPrompts.Builder().BuildCompressAsync("", Cv, new JobKeywords { Keywords = ["x"] }, 4600, 4000, CancellationToken.None);

        Assert.DoesNotContain("Required skills to keep", prompt.Text);
    }

    [Fact]
    public void Library_lists_the_compress_prompt_with_its_version()
    {
        var library = TestPrompts.Library();

        Assert.Contains(library.Definitions, d => d.Id == "compress-cv");
        Assert.Equal("compress-cv v1", library.CompressCv.DefaultVersion);
        Assert.Equal(
            ["{{CURRENT_CV_FILE}}", "{{VACANCY_FILE}}", "{{OUTPUT_FILE}}", "{{SUMMARY_FILE}}"],
            library.CompressCv.Placeholders.Select(p => p.Name));
    }
}

internal static class PromptBuilderNames
{
    public const string CompressedCv = Prompts.PromptBuilder.CompressedCvFileName;
}
