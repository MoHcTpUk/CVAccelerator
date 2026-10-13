using System.Text.Json;
using System.Text.Json.Nodes;
using CvAccelerator.Core.Cv;

namespace CvAccelerator.Core.Tests.Cv;

public sealed class CvJsonTests
{
    private static readonly string SamplePath = Path.Combine(AppContext.BaseDirectory, "samples", "base-cv.json");

    [Fact]
    public void Sample_RoundTrip_PreservesAllData()
    {
        var original = File.ReadAllText(SamplePath);

        var serialized = CvJson.Serialize(CvJson.Parse(original));

        JsonNode.DeepEquals(JsonNode.Parse(original), JsonNode.Parse(serialized)).ShouldBeTrue(serialized);
    }

    [Fact]
    public void Sample_IsParsedIntoTypedModel()
    {
        var cv = CvJson.Parse(File.ReadAllText(SamplePath));

        cv.Basics!.Name.ShouldBe("Oleg Shmatkov");
        cv.Basics.Location!.City.ShouldBe("Chisinau");
        cv.Work!.Count.ShouldBe(3);
        cv.Work[0].EndDate.ShouldBeNull();
        cv.Skills!.Count.ShouldBe(5);
        cv.Skills[0].Keywords!.Count.ShouldBe(11);
        cv.Skills[1].Keywords!.Count.ShouldBe(5);
        cv.Languages!.Count.ShouldBe(2);
        cv.Education![0].StudyType.ShouldBe("Bachelor's Degree");
        cv.ExtensionData!.ShouldContainKey("$schema");
    }

    [Fact]
    public void UnknownFields_AreKeptAtRootAndInNestedObjects()
    {
        const string json = """
            {
              "$schema": "https://example.com/schema.json",
              "custom": { "a": [1, 2] },
              "basics": { "name": "X", "pronouns": "they", "location": { "city": "C", "district": "D" } },
              "work": [ { "name": "W", "team": "Core" } ],
              "meta": { "version": "v1", "theme": "dark" }
            }
            """;

        var serialized = CvJson.Serialize(CvJson.Parse(json));

        JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(serialized)).ShouldBeTrue(serialized);
    }

    [Fact]
    public void MetaExtensions_AreSerializedInCamelCase()
    {
        var cv = new CvDocument
        {
            Meta = new CvMeta
            {
                TargetCompany = "Acme",
                TargetPosition = "Lead",
                AtsKeywords = ["C#", "NATS"],
            },
        };

        var meta = JsonNode.Parse(CvJson.Serialize(cv))!["meta"]!.AsObject();

        meta["targetCompany"]!.GetValue<string>().ShouldBe("Acme");
        meta["targetPosition"]!.GetValue<string>().ShouldBe("Lead");
        meta["atsKeywords"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["C#", "NATS"]);
    }

    [Fact]
    public void Serialize_OmitsNullsAndDoesNotEscapeUnicode()
    {
        var cv = new CvDocument { Basics = new CvBasics { Name = "Chișinău — ‘x’ & <y>" } };

        var json = CvJson.Serialize(cv);

        json.ShouldContain("Chișinău — ‘x’ & <y>");
        json.ShouldNotContain("null");
    }

    [Fact]
    public void BrokenJson_ThrowsWithErrorPosition()
    {
        var ex = Should.Throw<CvJsonException>(() => CvJson.Parse("{\n  \"basics\": { \"name\": }\n}"));

        ex.Message.ShouldContain("LineNumber: 1");
        ex.Message.ShouldContain("BytePositionInLine");
    }

    [Fact]
    public void WrongPropertyType_ThrowsWithPath()
    {
        var ex = Should.Throw<CvJsonException>(() => CvJson.Parse("""{ "work": { "name": "x" } }"""));

        ex.Message.ShouldContain("$.work");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"cv\"")]
    public void NonObjectInput_Throws(string json) =>
        Should.Throw<CvJsonException>(() => CvJson.Parse(json));

    [Fact]
    public void NonObjectElement_Throws()
    {
        using var document = JsonDocument.Parse("[1]");

        Should.Throw<CvJsonException>(() => CvJson.Parse(document.RootElement));
    }

    [Fact]
    public void ParseElement_ReturnsDocument()
    {
        using var document = JsonDocument.Parse("""{ "basics": { "name": "X" } }""");

        CvJson.Parse(document.RootElement).Basics!.Name.ShouldBe("X");
    }

    [Fact]
    public void TrailingCommasAndComments_AreAllowed()
    {
        const string json = """
            {
              // comment
              "basics": { "name": "X", /* inline */ },
              "skills": [ { "name": "S", "keywords": ["a", "b",], }, ],
            }
            """;

        var cv = CvJson.Parse(json);

        cv.Basics!.Name.ShouldBe("X");
        cv.Skills![0].Keywords.ShouldBe(["a", "b"]);
    }
}
