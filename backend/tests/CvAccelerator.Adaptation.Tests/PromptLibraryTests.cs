using CvAccelerator.Adaptation.Prompts;

namespace CvAccelerator.Adaptation.Tests;

public sealed class PromptLibraryTests
{
    private readonly InMemoryPromptStore _store = new();
    private readonly PromptLibrary _library;

    public PromptLibraryTests()
    {
        _library = new PromptLibrary(_store);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Definitions_ListAdaptCvWithItsPlaceholders()
    {
        var definition = _library.Definitions.ShouldHaveSingleItem();

        definition.ShouldBeSameAs(_library.AdaptCv);
        definition.Id.ShouldBe("adapt-cv");
        definition.Title.ShouldNotBeNullOrWhiteSpace();
        definition.DefaultVersion.ShouldBe("adapt-cv v4");
        definition.DefaultText.ShouldStartWith("# Task:");
        definition.DefaultText.ShouldNotContain("<!-- prompt:");
        definition.Placeholders.Select(p => (p.Name, p.Value)).ShouldBe(
        [
            ("{{VACANCY_FILE}}", "vacancy.txt"),
            ("{{BASE_CV_FILE}}", "base-cv.json"),
            ("{{OUTPUT_FILE}}", "adapted-cv.json"),
            ("{{SUMMARY_FILE}}", "summary.md"),
        ]);
        _library.Find("adapt-cv").ShouldBeSameAs(definition);
        _library.Find("no-such-prompt").ShouldBeNull();
    }

    /// <summary>Every placeholder of the default text is listed, so the UI tells the user about all of them.</summary>
    [Fact]
    public void DefaultText_UsesOnlyListedPlaceholders()
    {
        var text = _library.AdaptCv.Placeholders.Aggregate(_library.AdaptCv.DefaultText, (t, p) => t.Replace(p.Name, "", StringComparison.Ordinal));

        text.ShouldNotContain("{{");
    }

    [Fact]
    public async Task Get_WithoutUsersText_ReturnsDefault()
    {
        var state = await _library.GetAsync(_library.AdaptCv, Ct);

        state.Text.ShouldBe(_library.AdaptCv.DefaultText);
        state.Version.ShouldBe("adapt-cv v4");
        state.IsCustomized.ShouldBeFalse();
    }

    [Fact]
    public async Task Save_StoresTextWithLfLineEndings_AndVersionsItByHash()
    {
        var saved = await _library.SaveAsync(_library.AdaptCv, "line 1\r\nline 2", Ct);

        _store.Texts["adapt-cv"].ShouldBe("line 1\nline 2");
        saved.Text.ShouldBe("line 1\nline 2");
        saved.IsCustomized.ShouldBeTrue();
        saved.Version.ShouldMatch("^adapt-cv custom-[0-9a-f]{8}$");
        (await _library.GetAsync(_library.AdaptCv, Ct)).ShouldBe(saved);

        var other = await _library.SaveAsync(_library.AdaptCv, "line 1\nline 3", Ct);
        other.Version.ShouldNotBe(saved.Version);
    }

    [Fact]
    public async Task Save_DefaultText_RemovesUsersText()
    {
        _store.Texts["adapt-cv"] = "custom";

        var state = await _library.SaveAsync(_library.AdaptCv, _library.AdaptCv.DefaultText.Replace("\n", "\r\n", StringComparison.Ordinal), Ct);

        _store.Texts.ShouldBeEmpty();
        state.IsCustomized.ShouldBeFalse();
        state.Version.ShouldBe("adapt-cv v4");
    }

    [Fact]
    public async Task Reset_RemovesUsersText()
    {
        _store.Texts["adapt-cv"] = "custom";

        var state = await _library.ResetAsync(_library.AdaptCv, Ct);

        _store.Texts.ShouldBeEmpty();
        state.Text.ShouldBe(_library.AdaptCv.DefaultText);
        state.IsCustomized.ShouldBeFalse();
    }

    [Theory]
    [InlineData("# no version line\n{{OUTPUT_FILE}}")]
    [InlineData("")]
    public void ParseTemplate_RejectsTemplateWithoutVersion(string template)
    {
        Should.Throw<InvalidOperationException>(() => PromptLibrary.ParseTemplate(template));
    }

    [Fact]
    public void ParseTemplate_ParsesVersionAfterBom_AndNormalizesLineEndings()
    {
        PromptLibrary.ParseTemplate("﻿<!-- prompt: test v7 -->\r\nbody\r\nmore").ShouldBe(("test v7", "body\nmore"));
        PromptLibrary.ParseTemplate("<!-- prompt: test v7 -->").ShouldBe(("test v7", ""));
    }
}
