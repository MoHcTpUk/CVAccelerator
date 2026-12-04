using CvAccelerator.Core.Cv;
using Xunit;

namespace CvAccelerator.Core.Tests;

public sealed class CvVisibleTextTests
{
    [Fact]
    public void Fields_come_with_their_json_paths()
    {
        var cv = new CvDocument
        {
            Basics = new CvBasics { Name = "Jane", Summary = "Backend developer" },
            Work =
            [
                new CvWork { Name = "Acme", Position = "Dev", Highlights = ["First"] },
                new CvWork { Name = "Initech", Position = "Lead", Highlights = ["One", " ", "Three"] },
            ],
            Skills =
            [
                new CvSkill { Name = "Languages", Keywords = ["C#", "Go"] },
                new CvSkill { Name = "Cloud", Keywords = ["AWS", "", "Terraform", "Kubernetes"] },
            ],
            Meta = new CvMeta { AtsKeywords = ["Hidden"] },
        };

        var fields = CvVisibleText.Enumerate(cv).ToDictionary(f => f.Path, f => f.Text);

        Assert.Equal("Backend developer", fields["basics.summary"]);
        Assert.Equal("Three", fields["work[1].highlights[2]"]);
        Assert.False(fields.ContainsKey("work[1].highlights[1]"));
        Assert.Equal("Kubernetes", fields["skills[1].keywords[3]"]);
        Assert.Equal("Languages", fields["skills[0].name"]);
        Assert.DoesNotContain(fields.Values, v => v == "Hidden");
    }

    [Fact]
    public void Dates_are_formatted_as_printed()
    {
        var cv = new CvDocument { Work = [new CvWork { Position = "Dev", StartDate = "2022-03" }] };

        var fields = CvVisibleText.Enumerate(cv).ToDictionary(f => f.Path, f => f.Text);

        Assert.Equal("Mar 2022", fields["work[0].startDate"]);
    }

    [Fact]
    public void Work_without_heading_or_text_is_left_out()
    {
        var cv = new CvDocument { Work = [new CvWork { Location = "Berlin", StartDate = "2020" }] };

        Assert.Empty(CvVisibleText.Enumerate(cv));
    }
}
