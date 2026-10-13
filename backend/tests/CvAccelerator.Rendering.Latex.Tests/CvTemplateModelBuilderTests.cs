using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Rendering;

namespace CvAccelerator.Rendering.Latex.Tests;

public sealed class CvTemplateModelBuilderTests
{
    private const string Poison = "a\\b{c}d&e%f$g#h_i~j^k\nl";

    private readonly CvTemplateModelBuilder _builder = new();

    [Fact]
    public void Build_Layout_DefaultValues()
    {
        var layout = _builder.Build(new CvDocument(), LayoutOptions.Default).Layout;

        layout.ShouldBe(new LayoutModel
        {
            FontSize = "11",
            BaselineSkip = "13.64",
            Margin = "0.4in",
            NameSkip = "6pt",
            AddressSkip = "3pt",
            SectionSkip = "6pt",
            SectionLineSkip = "6pt",
            ParSkip = "6.82pt",
            BulletSep = "-3pt",
            JobSkip = "0pt",
        });
    }

    [Fact]
    public void Build_Layout_FractionalValuesAreRoundedAndInvariant()
    {
        var layout = _builder.Build(new CvDocument(), new LayoutOptions { FontSizePt = 10.5m, MarginIn = 0.35m, SectionSkipPt = 4.125m })
            .Layout;

        layout.FontSize.ShouldBe("10.5");
        layout.BaselineSkip.ShouldBe("13.02");
        layout.Margin.ShouldBe("0.35in");
        layout.SectionSkip.ShouldBe("4.13pt");
        layout.ParSkip.ShouldBe("6.51pt");
    }

    [Fact]
    public void Build_EmptyCv_AllSectionsEmpty()
    {
        var model = _builder.Build(new CvDocument(), LayoutOptions.Default);

        model.Name.ShouldBe("");
        model.Summary.ShouldBe("");
        model.AddressLines.ShouldBeEmpty();
        model.Skills.ShouldBeEmpty();
        model.Work.ShouldBeEmpty();
        model.Projects.ShouldBeEmpty();
        model.Education.ShouldBeEmpty();
        model.Certificates.ShouldBeEmpty();
        model.Awards.ShouldBeEmpty();
        model.Publications.ShouldBeEmpty();
        model.Volunteer.ShouldBeEmpty();
        model.Pdf.ShouldBe(new PdfMetadataModel("CV", "", "Curriculum Vitae", ""));
    }

    [Fact]
    public void Build_EmptyEntries_AreDropped()
    {
        var cv = new CvDocument
        {
            Work = [new CvWork(), new CvWork { Position = "Dev" }],
            Education = [new CvEducation { StartDate = "2013" }],
            Certificates = [new CvCertificate { Issuer = "X" }],
            Skills = [new CvSkill(), new CvSkill { Keywords = [" ", ""] }],
        };

        var model = _builder.Build(cv, LayoutOptions.Default);

        model.Work.Select(w => w.Position).ShouldBe(["Dev"]);
        model.Education.ShouldBeEmpty();
        model.Certificates.ShouldBeEmpty();
        model.Skills.ShouldBeEmpty();
    }

    [Fact]
    public void Build_BaseCv_SkillsEndWithLanguages()
    {
        var model = _builder.Build(TestCv.LoadBaseCv(), LayoutOptions.Default);

        model.Skills.Select(s => s.Name).ShouldBe(
            [@"Languages \& Frameworks", @"AI \& Tools", "Databases", "Architecture", @"Cloud, DevOps \& Process", "Spoken Languages"]);
        model.Skills[^1].Keywords.ShouldBe("English (B2, Upper-Intermediate), Russian (Native)");
        model.Skills[0].Keywords.ShouldStartWith(@"C\#, .NET 10, .NET Core");
    }

    [Fact]
    public void Build_LanguageWithoutFluency_HasNoParentheses()
    {
        var cv = new CvDocument { Languages = [new CvLanguage { Language = "Romanian" }, new CvLanguage { Fluency = "B1" }] };

        _builder.Build(cv, LayoutOptions.Default).Skills.ShouldBe([new SkillModel("Spoken Languages", "Romanian")]);
    }

    [Fact]
    public void Build_BaseCv_AddressLines()
    {
        var model = _builder.Build(TestCv.LoadBaseCv(), LayoutOptions.Default);

        model.AddressLines.ShouldBe(
        [
            @"Chisinau, Moldova \\ +373 60 790 996 \\ oleg.shmatkoff@gmail.com",
            @"\href{https://www.linkedin.com/in/shmatkov-oleg-199bab205}{linkedin.com/in/shmatkov-oleg-199bab205}",
        ]);
    }

    [Fact]
    public void Build_AddressLines_ProfileWithoutUrl_AddressFallbackAndBasicsUrl()
    {
        var cv = new CvDocument
        {
            Basics = new CvBasics
            {
                Location = new CvLocation { Address = "Main St 1" },
                Profiles = [new CvProfile { Network = "GitHub", Username = "user_1" }, new CvProfile()],
                Url = "https://me.dev/",
            },
        };

        _builder.Build(cv, LayoutOptions.Default).AddressLines.ShouldBe(
        [
            "Main St 1",
            @"GitHub: user\_1 \\ \href{https://me.dev/}{me.dev}",
        ]);
    }

    [Theory]
    [InlineData("Bachelor's degree", "Software Engineering", "Bachelor's degree in Software Engineering")]
    [InlineData("Bachelor", null, "Bachelor")]
    [InlineData(null, "Mathematics", "Mathematics")]
    [InlineData(null, null, "")]
    public void Build_EducationTitle(string? studyType, string? area, string expected)
    {
        var cv = new CvDocument { Education = [new CvEducation { StudyType = studyType, Area = area, Institution = "Uni" }] };

        _builder.Build(cv, LayoutOptions.Default).Education.ShouldBe([new EducationModel(expected, "Uni", "")]);
    }

    [Fact]
    public void Build_PdfKeywords_FromAtsKeywords()
    {
        var cv = new CvDocument
        {
            Skills = [new CvSkill { Keywords = ["Ignored"] }],
            Meta = new CvMeta { AtsKeywords = ["C#", "Kubernetes", "c#", " ", "CI/CD"] },
        };

        _builder.Build(cv, LayoutOptions.Default).Pdf.Keywords.ShouldBe(@"C\#, Kubernetes, CI/CD");
    }

    [Fact]
    public void Build_PdfKeywords_FromSkills_UniqueShortAndLimited()
    {
        var keywords = Enumerable.Range(1, 40).Select(i => $"K{i}").ToList();
        var cv = new CvDocument
        {
            Skills =
            [
                new CvSkill { Keywords = ["Docker", new string('x', 41), new string('y', 40)] },
                new CvSkill { Keywords = ["docker", .. keywords] },
            ],
            Meta = new CvMeta { AtsKeywords = [] },
        };

        var result = _builder.Build(cv, LayoutOptions.Default).Pdf.Keywords.Split(", ");

        result.Length.ShouldBe(CvTemplateModelBuilder.MaxPdfKeywords);
        result[..3].ShouldBe(["Docker", new string('y', 40), "K1"]);
        result[^1].ShouldBe("K38");
    }

    [Fact]
    public void Build_BaseCv_PdfMetadata()
    {
        var pdf = _builder.Build(TestCv.LoadBaseCv(), LayoutOptions.Default).Pdf;

        pdf.Title.ShouldBe("Oleg Shmatkov - Senior Software Engineer CV");
        pdf.Author.ShouldBe("Oleg Shmatkov");
        pdf.Subject.ShouldBe("Curriculum Vitae");
        var keywords = pdf.Keywords.Split(", ");
        keywords.Length.ShouldBe(35);
        keywords[..3].ShouldBe([@"C\#", ".NET 10", ".NET Core"]);
        keywords.ShouldContain("Claude Code");
        keywords[^1].ShouldBe("Scrum");
    }

    [Theory]
    [InlineData("Platform Engineer", "Senior Dev", "Ann - Platform Engineer CV")]
    [InlineData(null, "Senior Dev", "Ann - Senior Dev CV")]
    [InlineData(" ", null, "Ann CV")]
    public void Build_PdfTitle_PrefersTargetPosition(string? targetPosition, string? label, string expected)
    {
        var cv = new CvDocument
        {
            Basics = new CvBasics { Name = "Ann", Label = label },
            Meta = new CvMeta { TargetPosition = targetPosition },
        };

        _builder.Build(cv, LayoutOptions.Default).Pdf.Title.ShouldBe(expected);
    }

    [Fact]
    public void Build_Work_DescriptionFallsBackToSummary()
    {
        var cv = new CvDocument { Work = [new CvWork { Position = "A", Summary = "From summary" }, new CvWork { Position = "B" }] };

        _builder.Build(cv, LayoutOptions.Default).Work.Select(w => w.Description).ShouldBe(["From summary", ""]);
    }

    [Fact]
    public void Build_Projects_ContextAndLink()
    {
        var cv = new CvDocument
        {
            Projects =
            [
                new CvProject { Name = "P1", Entity = "ACME", Roles = ["Lead"], Url = "https://github.com/a/b", StartDate = "2021" },
                new CvProject { Name = "P2", Roles = ["Lead", "Developer"] },
            ],
        };

        var projects = _builder.Build(cv, LayoutOptions.Default).Projects;

        projects[0].Context.ShouldBe("ACME");
        projects[0].Link.ShouldBe(@"\href{https://github.com/a/b}{github.com/a/b}");
        projects[0].Dates.ShouldBe("2021 -- Present");
        projects[1].Context.ShouldBe("Lead, Developer");
        projects[1].Link.ShouldBe("");
    }

    [Fact]
    public void Build_PoisonedCv_EveryValueIsEscaped()
    {
        var cv = new CvDocument
        {
            Basics = new CvBasics
            {
                Name = Poison, Label = Poison, Email = Poison, Phone = Poison, Summary = Poison,
                Location = new CvLocation { City = Poison },
                Profiles = [new CvProfile { Network = Poison, Username = Poison }],
            },
            Work = [new CvWork { Name = Poison, Position = Poison, Location = Poison, Description = Poison, Highlights = [Poison] }],
            Projects = [new CvProject { Name = Poison, Entity = Poison, Description = Poison, Highlights = [Poison] }],
            Education = [new CvEducation { StudyType = Poison, Institution = Poison }],
            Certificates = [new CvCertificate { Name = Poison, Issuer = Poison }],
            Awards = [new CvAward { Title = Poison, Awarder = Poison, Summary = Poison }],
            Publications = [new CvPublication { Name = Poison, Publisher = Poison }],
            Volunteer = [new CvVolunteer { Position = Poison, Organization = Poison, Summary = Poison, Highlights = [Poison] }],
            Skills = [new CvSkill { Name = Poison, Keywords = [Poison] }],
            Languages = [new CvLanguage { Language = Poison }],
            Meta = new CvMeta { AtsKeywords = [Poison] },
        };
        var escaped = LatexEscaper.EscapeText(Poison);

        var model = _builder.Build(cv, LayoutOptions.Default);

        string[] values =
        [
            model.Name, model.Summary, model.Pdf.Author, model.Pdf.Keywords,
            model.Work[0].Position, model.Work[0].Company, model.Work[0].Location, model.Work[0].Description, model.Work[0].Highlights[0],
            model.Projects[0].Name, model.Projects[0].Context, model.Projects[0].Description, model.Projects[0].Highlights[0],
            model.Education[0].Title, model.Education[0].Institution,
            model.Certificates[0].Name, model.Certificates[0].Issuer,
            model.Awards[0].Title, model.Awards[0].Awarder, model.Awards[0].Summary,
            model.Publications[0].Name, model.Publications[0].Publisher,
            model.Volunteer[0].Position, model.Volunteer[0].Organization, model.Volunteer[0].Summary, model.Volunteer[0].Highlights[0],
            model.Skills[0].Name, model.Skills[0].Keywords, model.Skills[1].Keywords,
        ];

        values.ShouldAllBe(v => v == escaped);
        model.Pdf.Title.ShouldBe($"{escaped} - {escaped} CV");
        model.AddressLines.ShouldBe([$@"{escaped} \\ {escaped} \\ {escaped}", $@"{escaped}: {escaped}"]);
    }
}
