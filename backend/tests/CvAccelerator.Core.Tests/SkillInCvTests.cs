using System.Text.Json;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Scoring;
using Xunit;

namespace CvAccelerator.Core.Tests;

public sealed class SkillInCvTests
{
    private static readonly CvDocument BaseCv = new()
    {
        Basics = new CvBasics { Summary = "Backend developer building REST API services." },
        Skills = [new CvSkill { Name = "Backend", Keywords = ["ASP.NET Core", "PostgreSQL"] }],
        Meta = new CvMeta { AtsKeywords = ["Kubernetes"] },
    };

    private static JobKeywords Keywords(params SkillInCv[] marks) => new()
    {
        RequiredSkills = [".NET", "RESTful APIs", "Kubernetes"],
        PreferredSkills = ["SQL"],
        InCv = marks,
    };

    [Fact]
    public void Json_without_in_cv_reads_as_null()
    {
        var keywords = JsonSerializer.Deserialize<JobKeywords>("""{"required_skills":["Go"]}""")!;

        Assert.Null(keywords.InCv);
    }

    [Fact]
    public void In_cv_survives_a_round_trip()
    {
        var keywords = Keywords(new SkillInCv(".NET", "ASP.NET Core"));

        var restored = JsonSerializer.Deserialize<JobKeywords>(JsonSerializer.Serialize(keywords, CvJson.Options), CvJson.Options)!;

        Assert.Equal([new SkillInCv(".NET", "ASP.NET Core")], restored.InCv);
    }

    [Fact]
    public void Malformed_in_cv_reads_as_null_and_malformed_entries_are_skipped()
    {
        Assert.Null(JsonSerializer.Deserialize<JobKeywords>("""{"in_cv":"oops"}""")!.InCv);

        var keywords = JsonSerializer.Deserialize<JobKeywords>(
            """{"in_cv":[1,{"term":"Go"},{"term":"Go","evidence":"Golang"},{"term":null,"evidence":"x"}]}""")!;

        Assert.Equal([new SkillInCv("Go", "Golang")], keywords.InCv);
    }

    [Fact]
    public void Restrict_does_not_use_in_cv()
    {
        var keywords = Keywords(new SkillInCv(".NET", "ASP.NET Core"));

        var restricted = keywords.Restrict(SkillSelection.Create(keywords, ["SQL"], unselectedAllowed: false));

        Assert.Equal(["SQL"], restricted.PreferredSkills);
        Assert.Empty(restricted.RequiredSkills!);
    }

    [Fact]
    public void Synonym_with_real_evidence_is_kept_in_the_list_spelling()
    {
        var checkedKeywords = Keywords(new SkillInCv(" restful apis ", "REST API")).WithCheckedInCv(BaseCv);

        Assert.Equal([new SkillInCv("RESTful APIs", "REST API")], checkedKeywords.InCv);
    }

    [Fact]
    public void Evidence_missing_from_the_cv_is_dropped()
    {
        var checkedKeywords = Keywords(new SkillInCv("Kubernetes", "Kubernetes")).WithCheckedInCv(BaseCv with { Meta = null });

        Assert.Empty(checkedKeywords.InCv!);
    }

    [Fact]
    public void Evidence_found_only_in_meta_is_dropped()
    {
        var checkedKeywords = Keywords(new SkillInCv("Kubernetes", "Kubernetes")).WithCheckedInCv(BaseCv);

        Assert.Empty(checkedKeywords.InCv!);
    }

    [Fact]
    public void Mark_for_a_term_not_extracted_is_dropped()
    {
        var checkedKeywords = Keywords(new SkillInCv("PostgreSQL", "PostgreSQL")).WithCheckedInCv(BaseCv);

        Assert.Empty(checkedKeywords.InCv!);
    }

    [Fact]
    public void One_mark_per_term_the_first_that_holds()
    {
        var checkedKeywords = Keywords(
                new SkillInCv(".NET", "C#"),
                new SkillInCv(".NET", "ASP.NET Core"),
                new SkillInCv(".net", "Backend"))
            .WithCheckedInCv(BaseCv);

        Assert.Equal([new SkillInCv(".NET", "ASP.NET Core")], checkedKeywords.InCv);
    }

    [Theory]
    [InlineData("ASP.NET `Core`")]
    [InlineData("ASP.NET\nCore")]
    [InlineData("")]
    public void Unsafe_evidence_is_dropped(string evidence)
    {
        var checkedKeywords = Keywords(new SkillInCv(".NET", evidence)).WithCheckedInCv(BaseCv);

        Assert.Empty(checkedKeywords.InCv!);
    }

    [Fact]
    public void Without_a_cv_only_the_term_and_safety_are_checked()
    {
        var checkedKeywords = Keywords(
                new SkillInCv("Kubernetes", "Kubernetes"),
                new SkillInCv("Rust", "Rust"),
                new SkillInCv("SQL", "bad `evidence`"))
            .WithCheckedInCv(null);

        Assert.Equal([new SkillInCv("Kubernetes", "Kubernetes")], checkedKeywords.InCv);
    }

    [Fact]
    public void No_marks_stay_null()
    {
        Assert.Null((Keywords() with { InCv = null }).WithCheckedInCv(BaseCv).InCv);
    }
}
