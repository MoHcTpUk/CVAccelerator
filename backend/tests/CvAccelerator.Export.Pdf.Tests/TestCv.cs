using System.Text.Json.Nodes;
using CvAccelerator.Core.Cv;

namespace CvAccelerator.Export.Pdf.Tests;

internal static class TestCv
{
    public const string Poison = "x\\y{z}&50%$#_~^ a--b\nnext line";

    public static CvDocument LoadBaseCv() =>
        CvJson.Parse(File.ReadAllText(TestPaths.OutputFile("samples", "base-cv.json")));

    /// <summary>Base CV with every work highlight list repeated <paramref name="factor"/> times.</summary>
    public static CvDocument WithRepeatedHighlights(int factor)
    {
        var cv = LoadBaseCv();
        return cv with
        {
            Work = cv.Work!
                .Select(w => w with { Highlights = Enumerable.Repeat(w.Highlights ?? [], factor).SelectMany(h => h).ToList() })
                .ToList(),
        };
    }

    /// <summary>Base CV with <see cref="Poison"/> appended to every string value.</summary>
    public static CvDocument Poisoned()
    {
        var node = JsonNode.Parse(CvJson.Serialize(LoadBaseCv()))!;
        PoisonStrings(node);
        return CvJson.Parse(node.ToJsonString());
    }

    private static void PoisonStrings(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj.ToList())
                {
                    if (value is JsonValue v && v.TryGetValue<string>(out var s))
                        obj[key] = key == "$schema" ? s : s + Poison;
                    else if (value is not null)
                        PoisonStrings(value);
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue v && v.TryGetValue<string>(out var s))
                        array[i] = s + Poison;
                    else if (array[i] is { } child)
                        PoisonStrings(child);
                }

                break;
        }
    }
}
