using System.Text.Json;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Rendering;
using CvAccelerator.Rendering.Latex;
using Xunit;

namespace CvAccelerator.Core.Tests;

public sealed class CvTextLengthTests
{
    [Fact]
    public void Meta_does_not_count()
    {
        var cv = FullCv();
        var changed = cv with
        {
            Meta = new CvMeta { AtsKeywords = ["Kubernetes", "Terraform"], TargetCompany = "Acme", TargetPosition = "Lead" },
        };

        Assert.Equal(CvTextLength.Count(cv), CvTextLength.Count(changed));
    }

    [Fact]
    public void Profile_urls_and_schema_do_not_count()
    {
        var cv = FullCv();
        var changed = CvJson.Parse(CvJson.Serialize(cv with
        {
            Basics = cv.Basics! with
            {
                Url = "https://example.com/a-much-longer-url",
                Profiles =
                [
                    cv.Basics.Profiles![0],
                    new CvProfile { Network = "GitHub", Username = "jdoe", Url = "https://github.com/another-user" },
                ],
            },
        }).Replace("{", """{"$schema": "https://example.com/schema.json",""", StringComparison.Ordinal));

        Assert.Equal(CvTextLength.Count(cv), CvTextLength.Count(changed));
    }

    [Fact]
    public void Fifty_more_characters_in_a_highlight_add_fifty()
    {
        var cv = FullCv();
        var work = cv.Work![0];
        var longer = cv with
        {
            Work = [work with { Highlights = [work.Highlights![0] + new string('x', 50), .. work.Highlights.Skip(1)] }, .. cv.Work.Skip(1)],
        };

        Assert.Equal(CvTextLength.Count(cv) + 50, CvTextLength.Count(longer));
    }

    [Fact]
    public void Same_cv_gives_same_length()
    {
        Assert.Equal(CvTextLength.Count(FullCv()), CvTextLength.Count(CvJson.Parse(CvJson.Serialize(FullCv()))));
    }

    [Fact]
    public void Whitespace_is_counted_as_printed()
    {
        var cv = new CvDocument { Basics = new CvBasics { Summary = "  Senior   developer \n" } };

        Assert.Equal("Senior developer".Length, CvTextLength.Count(cv));
    }

    [Fact]
    public void Dates_are_counted_as_formatted()
    {
        var cv = new CvDocument { Work = [new CvWork { Position = "Dev", StartDate = "2022-03" }] };

        // "Dev" + "Mar 2022 – Present"
        Assert.Equal(3 + "Mar 2022 – Present".Length, CvTextLength.Count(cv));
    }

    public static TheoryData<string> VisibleFields() => [.. Clearings.Keys];

    /// <summary>Each field the template prints adds to the length.</summary>
    [Theory]
    [MemberData(nameof(VisibleFields))]
    public void Every_visible_field_counts(string field)
    {
        var cv = FullCv();

        Assert.True(CvTextLength.Count(cv) > CvTextLength.Count(Clearings[field](cv)), $"{field} does not count");
    }

    /// <summary>Guards against drift from the template: a change the template shows must change the length.</summary>
    [Theory]
    [MemberData(nameof(VisibleFields))]
    public void Every_field_the_template_prints_is_visible_to_the_builder(string field)
    {
        var cv = FullCv();

        Assert.NotEqual(Model(cv), Model(Clearings[field](cv)));
    }

    private static string Model(CvDocument cv)
    {
        var model = new CvTemplateModelBuilder().Build(cv, LayoutOptions.Default);
        // PDF metadata is not on the page.
        return JsonSerializer.Serialize(model with { Pdf = new PdfMetadataModel("", "", "", "") });
    }

    private static readonly Dictionary<string, Func<CvDocument, CvDocument>> Clearings = new()
    {
        ["basics.name"] = cv => cv with { Basics = cv.Basics! with { Name = null } },
        ["basics.phone"] = cv => cv with { Basics = cv.Basics! with { Phone = null } },
        ["basics.email"] = cv => cv with { Basics = cv.Basics! with { Email = null } },
        ["basics.location"] = cv => cv with { Basics = cv.Basics! with { Location = null } },
        ["basics.profiles (no url)"] = cv => cv with { Basics = cv.Basics! with { Profiles = null } },
        ["basics.summary"] = cv => cv with { Basics = cv.Basics! with { Summary = null } },
        ["work.position"] = cv => cv with { Work = [cv.Work![0] with { Position = null }] },
        ["work.name"] = cv => cv with { Work = [cv.Work![0] with { Name = null }] },
        ["work.location"] = cv => cv with { Work = [cv.Work![0] with { Location = null }] },
        ["work.dates"] = cv => cv with { Work = [cv.Work![0] with { StartDate = null, EndDate = null }] },
        ["work.description"] = cv => cv with { Work = [cv.Work![0] with { Description = null }] },
        ["work.highlights"] = cv => cv with { Work = [cv.Work![0] with { Highlights = null }] },
        ["projects.name"] = cv => cv with { Projects = [cv.Projects![0] with { Name = null }] },
        ["projects.dates"] = cv => cv with { Projects = [cv.Projects![0] with { StartDate = null, EndDate = null }] },
        ["projects.entity"] = cv => cv with { Projects = [cv.Projects![0] with { Entity = null }] },
        ["projects.description"] = cv => cv with { Projects = [cv.Projects![0] with { Description = null }] },
        ["projects.highlights"] = cv => cv with { Projects = [cv.Projects![0] with { Highlights = null }] },
        ["skills.name"] = cv => cv with { Skills = [cv.Skills![0] with { Name = null }] },
        ["skills.keywords"] = cv => cv with { Skills = [cv.Skills![0] with { Keywords = null }] },
        ["languages"] = cv => cv with { Languages = null },
        ["education.studyType"] = cv => cv with { Education = [cv.Education![0] with { StudyType = null }] },
        ["education.area"] = cv => cv with { Education = [cv.Education![0] with { Area = null }] },
        ["education.institution"] = cv => cv with { Education = [cv.Education![0] with { Institution = null }] },
        ["education.dates"] = cv => cv with { Education = [cv.Education![0] with { StartDate = null, EndDate = null }] },
        ["certificates"] = cv => cv with { Certificates = null },
        ["awards"] = cv => cv with { Awards = null },
        ["publications"] = cv => cv with { Publications = null },
        ["volunteer"] = cv => cv with { Volunteer = null },
    };

    private static CvDocument FullCv() => new()
    {
        Basics = new CvBasics
        {
            Name = "Jane Doe",
            Label = "Engineer",
            Email = "jane@example.com",
            Phone = "+1 555 0100",
            Url = "https://jane.example.com",
            Summary = "Backend engineer with ten years of experience.",
            Location = new CvLocation { City = "Berlin", Region = "BE" },
            Profiles =
            [
                new CvProfile { Network = "Telegram", Username = "janedoe" },
                new CvProfile { Network = "GitHub", Username = "jane", Url = "https://github.com/jane" },
            ],
        },
        Work =
        [
            new CvWork
            {
                Name = "Acme",
                Position = "Senior Engineer",
                Location = "Berlin",
                StartDate = "2020-01",
                EndDate = "2024-05",
                Description = "Payments platform",
                Highlights = ["Cut latency by 40%", "Led a team of 5"],
                Url = "https://acme.example.com",
            },
        ],
        Projects =
        [
            new CvProject
            {
                Name = "OpenThing",
                StartDate = "2019",
                Entity = "Open source",
                Description = "A library",
                Highlights = ["1k stars"],
                Url = "https://github.com/jane/openthing",
            },
        ],
        Skills = [new CvSkill { Name = "Backend", Keywords = ["C#", ".NET", "PostgreSQL"] }],
        Languages = [new CvLanguage { Language = "English", Fluency = "C1" }],
        Education =
        [
            new CvEducation { Institution = "TU Berlin", StudyType = "MSc", Area = "Computer Science", StartDate = "2010", EndDate = "2012" },
        ],
        Certificates = [new CvCertificate { Name = "CKA", Issuer = "CNCF", Date = "2021-06" }],
        Awards = [new CvAward { Title = "Engineer of the year", Awarder = "Acme", Date = "2022", Summary = "For payments" }],
        Publications = [new CvPublication { Name = "On queues", Publisher = "Blog", ReleaseDate = "2023-02" }],
        Volunteer = [new CvVolunteer { Organization = "Code Club", Position = "Mentor", StartDate = "2018", Summary = "Taught kids" }],
        Meta = new CvMeta { AtsKeywords = ["C#"], TargetCompany = "Initech" },
    };
}
