using System.Globalization;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Rendering.Latex.Tests;

public sealed class ScribanLatexRendererTests
{
    private static string GoldenPath => Path.Combine(TestPaths.SourceDirectory, "Golden", "base-cv.tex");

    [Fact]
    public void Render_BaseCv_MatchesGolden()
    {
        var actual = Normalize(CreateRenderer().Render(TestCv.LoadBaseCv(), LayoutOptions.Default).Source);

        if (Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(GoldenPath, actual);
            return;
        }

        File.Exists(GoldenPath).ShouldBeTrue($"Golden file is missing: {GoldenPath}. Run with UPDATE_GOLDEN=1.");
        actual.ShouldBe(Normalize(File.ReadAllText(GoldenPath)), "Run with UPDATE_GOLDEN=1 to accept the new output.");
    }

    [Fact]
    public void Render_UnderRussianCulture_IsIdentical()
    {
        var renderer = CreateRenderer();
        var cv = TestCv.LoadBaseCv();
        var layout = new LayoutOptions { FontSizePt = 10.5m, MarginIn = 0.35m };
        var invariant = WithCulture(CultureInfo.InvariantCulture, () => renderer.Render(cv, layout).Source);

        var russian = WithCulture(new CultureInfo("ru-RU"), () => renderer.Render(cv, layout).Source);

        russian.ShouldBe(invariant);
        russian.ShouldContain(@"\setresumefontsize{10.5}{13.02}");
        russian.ShouldContain("margin=0.35in");
    }

    [Fact]
    public void Render_ReturnsAssetsDirectoryAndLayout()
    {
        var layout = new LayoutOptions { FontSizePt = 10m };

        var document = CreateRenderer().Render(TestCv.LoadBaseCv(), layout);

        Path.IsPathRooted(document.AssetsDirectory).ShouldBeTrue();
        File.Exists(Path.Combine(document.AssetsDirectory, "resume.cls")).ShouldBeTrue();
        document.Layout.ShouldBe(layout);
    }

    [Fact]
    public void Render_EmptyCv_HasNoSections()
    {
        var source = CreateRenderer().Render(new CvDocument(), LayoutOptions.Default).Source;

        source.ShouldNotContain(@"\begin{rSection}");
        source.ShouldNotContain(@"\address");
        source.ShouldContain(@"\begin{document}");
        source.ShouldContain(@"\end{document}");
    }

    [Fact]
    public void Render_AllSections_InOrder()
    {
        var cv = new CvDocument
        {
            Basics = new CvBasics { Name = "Ann", Summary = "S" },
            Skills = [new CvSkill { Name = "Tech", Keywords = ["C#"] }],
            Work = [new CvWork { Position = "Dev", Name = "ACME", StartDate = "2020" }],
            Projects = [new CvProject { Name = "P", Highlights = ["Did X"] }],
            Education = [new CvEducation { Institution = "Uni" }],
            Certificates = [new CvCertificate { Name = "CKA", Date = "2023-05" }],
            Awards = [new CvAward { Title = "Best", Summary = "For Y" }],
            Publications = [new CvPublication { Name = "Paper" }],
            Volunteer = [new CvVolunteer { Position = "Mentor", Organization = "Club" }],
            Interests = [new CvInterest { Name = "Chess" }],
            References = [new CvReference { Name = "Bob" }],
        };

        var source = CreateRenderer().Render(cv, LayoutOptions.Default).Source;

        string[] sections =
            ["Summary", "Skills", "Work Experience", "Projects", "Education", "Certifications", "Awards", "Publications", "Volunteer Experience"];
        var positions = sections.Select(s => source.IndexOf($@"\begin{{rSection}}{{{s}}}", StringComparison.Ordinal)).ToList();
        positions.ShouldAllBe(p => p >= 0);
        positions.ShouldBeInOrder();
        source.ShouldNotContain("Chess");
        source.ShouldNotContain("Bob");
        source.ShouldContain(@"\rJob{Dev}{2020 -- Present}{ACME}{}{}");
        source.ShouldContain(@"\rEntry{CKA}{}{May 2023}");
        source.ShouldContain(@"\item Did X");
    }

    [Fact]
    public void Render_BrokenTemplate_ThrowsWithScribanMessage()
    {
        var root = CreateTemplateRoot("{{ for x in }}");

        var ex = Should.Throw<LatexRenderException>(() => CreateRenderer(root).Render(new CvDocument(), LayoutOptions.Default));

        ex.Step.ShouldBe("render-latex");
        ex.Message.ShouldContain("Ошибка разбора шаблона");
        ex.Details.ShouldNotBeNullOrWhiteSpace();
        ex.Details.ShouldContain("cv.tex.scriban");
        ex.Details.ShouldContain("error");
    }

    [Fact]
    public void Render_UnknownVariable_ThrowsBecauseOfStrictVariables()
    {
        var root = CreateTemplateRoot(@"\name{ {{~ nmae ~}} }");

        var ex = Should.Throw<LatexRenderException>(() => CreateRenderer(root).Render(new CvDocument(), LayoutOptions.Default));

        ex.Message.ShouldContain("Ошибка выполнения шаблона");
        ex.Message.ShouldContain("nmae");
    }

    [Fact]
    public void Render_UnknownMember_Throws()
    {
        var root = CreateTemplateRoot("{{ layout.font_sise }}");

        Should.Throw<LatexRenderException>(() => CreateRenderer(root).Render(new CvDocument(), LayoutOptions.Default));
    }

    [Fact]
    public void Render_MissingTemplateDirectory_Throws()
    {
        var root = Directory.CreateTempSubdirectory("cvacc-latex-").FullName;

        var ex = Should.Throw<LatexRenderException>(() => CreateRenderer(root, "nope").Render(new CvDocument(), LayoutOptions.Default));

        ex.Message.ShouldContain("«nope»");
        ex.Message.ShouldContain("не найдена");
        ex.Details!.ShouldContain(Path.Combine(root, "nope"));
    }

    [Fact]
    public void Render_MissingTemplateFile_Throws()
    {
        var root = Directory.CreateTempSubdirectory("cvacc-latex-").FullName;
        Directory.CreateDirectory(Path.Combine(root, "default"));

        var ex = Should.Throw<LatexRenderException>(() => CreateRenderer(root).Render(new CvDocument(), LayoutOptions.Default));

        ex.Message.ShouldContain("не найден");
        ex.Details!.ShouldEndWith("cv.tex.scriban");
    }

    [Fact]
    public async Task Render_Concurrently_ProducesSameOutput()
    {
        var renderer = CreateRenderer();
        var cv = TestCv.LoadBaseCv();

        var results = await Task.WhenAll(Enumerable.Range(0, 16)
            .Select(_ => Task.Run(() => renderer.Render(cv, LayoutOptions.Default).Source, TestContext.Current.CancellationToken)));

        results.Distinct().Count().ShouldBe(1);
    }

    /// <summary>Writes cv.tex and resume.cls for samples/base-cv.json to TestResults/base-cv/ for manual compilation.</summary>
    [Fact]
    public void WriteBaseCvForManualCompilation()
    {
        var document = CreateRenderer().Render(TestCv.LoadBaseCv(), LayoutOptions.Default);
        var output = Path.Combine(TestPaths.RepositoryRoot.FullName, "TestResults", "base-cv");
        Directory.CreateDirectory(output);

        File.WriteAllText(Path.Combine(output, "cv.tex"), document.Source);
        File.Copy(Path.Combine(document.AssetsDirectory, "resume.cls"), Path.Combine(output, "resume.cls"), overwrite: true);

        File.Exists(Path.Combine(output, "cv.tex")).ShouldBeTrue();
    }

    internal static ScribanLatexRenderer CreateRenderer(string? templatesRoot = null, string template = "default")
    {
        var options = new LatexOptions { Template = template };
        if (templatesRoot is not null)
            options.TemplatesRoot = templatesRoot;

        return new ScribanLatexRenderer(Options.Create(options), new CvTemplateModelBuilder());
    }

    private static string CreateTemplateRoot(string templateText)
    {
        var root = Directory.CreateTempSubdirectory("cvacc-latex-").FullName;
        var directory = Directory.CreateDirectory(Path.Combine(root, "default"));
        File.WriteAllText(Path.Combine(directory.FullName, LatexOptions.TemplateFileName), templateText);
        return root;
    }

    private static string Normalize(string text) => text.ReplaceLineEndings("\n");

    private static T WithCulture<T>(CultureInfo culture, Func<T> action)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
