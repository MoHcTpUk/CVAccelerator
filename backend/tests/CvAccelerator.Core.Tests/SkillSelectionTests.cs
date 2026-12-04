using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Scoring;
using Xunit;

namespace CvAccelerator.Core.Tests;

public sealed class SkillSelectionTests
{
    private static readonly JobKeywords Keywords = new()
    {
        Role = "Backend Engineer",
        RequiredSkills = ["Go", "Terraform", "Kubernetes"],
        PreferredSkills = ["Kafka", "kubernetes"],
        Keywords = ["CI/CD"],
    };

    [Fact]
    public void Restrict_keeps_only_selected_terms_in_each_list()
    {
        var selection = SkillSelection.Create(Keywords, ["go", "Kafka"], unselectedAllowed: false);

        var restricted = Keywords.Restrict(selection);

        Assert.Equal(["Go"], restricted.RequiredSkills);
        Assert.Equal(["Kafka"], restricted.PreferredSkills);
        Assert.Empty(restricted.Keywords!);
        Assert.Equal("Backend Engineer", restricted.Role);
    }

    [Fact]
    public void Create_splits_extracted_terms_in_posting_order()
    {
        var selection = SkillSelection.Create(Keywords, ["CI/CD", "terraform"], unselectedAllowed: true);

        Assert.Equal(["Terraform", "CI/CD"], selection.Selected);
        Assert.Equal(["Go", "Kubernetes", "Kafka"], selection.Unselected);
        Assert.True(selection.UnselectedAllowed);
    }

    [Fact]
    public void Create_rejects_a_term_that_was_not_extracted()
    {
        Assert.Throws<ArgumentException>(() => SkillSelection.Create(Keywords, ["Go", "Rust"], unselectedAllowed: false));
    }

    [Fact]
    public void Sanitized_drops_unsafe_terms_and_cross_list_duplicates()
    {
        var keywords = new JobKeywords
        {
            RequiredSkills = [" Go ", "bad`term", "Go"],
            PreferredSkills = ["go", "Kafka"],
            Keywords = [new string('x', 81)],
        };

        var sanitized = keywords.Sanitized();

        Assert.Equal(["Go"], sanitized.RequiredSkills);
        Assert.Equal(["Kafka"], sanitized.PreferredSkills);
        Assert.Empty(sanitized.Keywords!);
    }
}

public sealed class SkillSelectionGuardTests
{
    private static CvDocument Cv(
        string summary = "Backend developer",
        IReadOnlyList<string>? highlights = null,
        IReadOnlyList<CvSkill>? skills = null) => new()
    {
        Basics = new CvBasics { Name = "Jane", Summary = summary },
        Work = [new CvWork { Name = "Acme", Position = "Dev", Highlights = highlights ?? ["Built APIs", "Shipped features"] }],
        Skills = skills ?? [new CvSkill { Name = "Languages", Keywords = ["C#", "Go"] }],
        Meta = new CvMeta { AtsKeywords = ["Kubernetes"] },
    };

    private static SkillSelection Selection(string[] selected, string[] unselected, bool allowed = false) =>
        new(selected, unselected, allowed);

    [Fact]
    public void Missing_selected_skill_is_added_to_skills()
    {
        var result = SkillSelectionGuard.Apply(Cv(), Selection(["Terraform"], []));

        Assert.Equal(["C#", "Go", "Terraform"], result.Cv.Skills![0].Keywords);
        Assert.Equal(["Terraform"], result.Added);
        Assert.Empty(result.Violations);
    }

    [Fact]
    public void Selected_skill_is_added_in_a_new_group_when_there_is_none()
    {
        var result = SkillSelectionGuard.Apply(Cv(skills: []), Selection(["Go"], []));

        var group = Assert.Single(result.Cv.Skills!);
        Assert.Equal(SkillSelectionGuard.NewGroupName, group.Name);
        Assert.Equal(["Go"], group.Keywords);
    }

    [Fact]
    public void Selected_skill_present_in_a_highlight_is_not_added()
    {
        var cv = Cv(highlights: ["Provisioned infra with terraform"]);

        var result = SkillSelectionGuard.Apply(cv, Selection(["Terraform"], []));

        Assert.Same(cv, result.Cv);
        Assert.Empty(result.Added);
    }

    [Fact]
    public void Unselected_skill_from_the_base_cv_is_removed_from_skills()
    {
        var cv = Cv(skills:
        [
            new CvSkill { Name = "Languages", Keywords = ["C#", "Go"] },
            new CvSkill { Name = "Cloud", Keywords = ["Kubernetes (basic)"] },
        ]);

        var result = SkillSelectionGuard.Apply(cv, Selection([], ["Kubernetes"]));

        var group = Assert.Single(result.Cv.Skills!);
        Assert.Equal("Languages", group.Name);
        Assert.Equal(["Kubernetes (basic)"], result.Removed);
        Assert.Empty(result.Violations);
    }

    [Fact]
    public void Unselected_skill_in_a_highlight_is_a_violation_and_the_text_stays()
    {
        var cv = Cv(highlights: ["Built APIs", "Migrated services to Kubernetes"]);

        var result = SkillSelectionGuard.Apply(cv, Selection([], ["Kubernetes"]));

        Assert.Equal("Migrated services to Kubernetes", result.Cv.Work![0].Highlights![1]);
        var violation = Assert.Single(result.Violations);
        Assert.Equal(new SkillViolation("Kubernetes", "work[0].highlights[1]"), violation);
        Assert.Contains("Kubernetes (work[0].highlights[1])", result.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void Unselected_skill_in_a_group_name_is_a_violation()
    {
        var cv = Cv(skills: [new CvSkill { Name = "Kubernetes", Keywords = ["Helm"] }]);

        var result = SkillSelectionGuard.Apply(cv, Selection([], ["Kubernetes"]));

        Assert.Equal("Kubernetes", result.Cv.Skills![0].Name);
        Assert.Equal([new SkillViolation("Kubernetes", "skills[0].name")], result.Violations);
    }

    [Fact]
    public void Unselected_skill_is_kept_when_invention_of_skills_is_on()
    {
        var cv = Cv(
            highlights: ["Migrated services to Kubernetes"],
            skills: [new CvSkill { Name = "Cloud", Keywords = ["Kubernetes"] }]);

        var result = SkillSelectionGuard.Apply(cv, Selection([], ["Kubernetes"], allowed: true));

        Assert.Same(cv, result.Cv);
        Assert.Empty(result.Violations);
        Assert.Null(result.Report);
    }

    [Fact]
    public void Part_of_another_word_is_not_a_violation()
    {
        var cv = Cv(summary: "JavaScript developer", skills: [new CvSkill { Name = "Web", Keywords = ["JavaScript"] }]);

        var result = SkillSelectionGuard.Apply(cv, Selection([], ["Java"]));

        Assert.Same(cv, result.Cv);
        Assert.Empty(result.Violations);
    }

    [Fact]
    public void Meta_is_not_checked()
    {
        var result = SkillSelectionGuard.Apply(Cv(), Selection([], ["Kubernetes"]));

        Assert.Empty(result.Violations);
    }

    [Fact]
    public void Selected_term_containing_an_unselected_one_comes_back_and_is_reported()
    {
        var cv = Cv(skills: [new CvSkill { Name = "Java", Keywords = ["Java", "Spring Boot", "Spring"] }]);

        var result = SkillSelectionGuard.Apply(cv, Selection(["Spring Boot"], ["Spring"]));

        Assert.Equal(["Java", "Spring Boot"], result.Cv.Skills![0].Keywords);
        Assert.Equal(["Spring Boot", "Spring"], result.Removed);
        Assert.Equal(["Spring Boot"], result.Added);
        Assert.Equal([new SkillViolation("Spring", "skills[0].keywords[1]")], result.Violations);
    }
}
