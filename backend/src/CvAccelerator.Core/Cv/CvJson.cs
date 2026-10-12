using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CvAccelerator.Core.Cv;

/// <summary>Single entry point for CV (de)serialization.</summary>
public static class CvJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    public static CvDocument Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        if (string.IsNullOrWhiteSpace(json))
            throw new CvJsonException("CV JSON пустой.");

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
        }
        catch (JsonException ex)
        {
            throw CreateParseException(ex);
        }

        using (document)
        {
            return Parse(document.RootElement);
        }
    }

    public static CvDocument Parse(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new CvJsonException(
                $"CV JSON должен быть объектом, получено: {element.ValueKind}.");

        try
        {
            return element.Deserialize<CvDocument>(Options)
                ?? throw new CvJsonException("CV JSON не содержит данных.");
        }
        catch (JsonException ex)
        {
            throw CreateParseException(ex);
        }
    }

    public static string Serialize(CvDocument cv)
    {
        ArgumentNullException.ThrowIfNull(cv);
        return JsonSerializer.Serialize(cv, Options);
    }

    private static CvJsonException CreateParseException(JsonException ex) =>
        new($"Некорректный CV JSON: {ex.Message}", ex);

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}

/// <summary>CV JSON could not be parsed. The message includes the JSON path and position of the error.</summary>
public sealed class CvJsonException : Exception
{
    public CvJsonException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
