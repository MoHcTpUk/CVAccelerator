using System.Text;
using System.Text.Json;

namespace CvAccelerator.Core.UserTexts;

/// <summary>
/// The achievements as the UI keeps them: a JSON array of <c>{ "job": "...", "text": "..." }</c>, one entry per job
/// («Достижения по работе», one tab per job). <see cref="ToPromptText"/> joins them into the one text the agent gets.
/// </summary>
public static class AchievementsText
{
    /// <summary>
    /// One Markdown section per job with achievements (<c>## job</c> and its text) in the order of the tabs, after the
    /// entries without a job (their text alone, the most recent job's); empty entries are left out. A text that is not
    /// such an array (free text saved before the jobs were split, or sent by an API client) is returned as is. Trimmed.
    /// </summary>
    public static string ToPromptText(string? saved)
    {
        if (string.IsNullOrWhiteSpace(saved))
            return "";
        var trimmed = saved.Trim();
        if (!trimmed.StartsWith('['))
            return trimmed;

        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(trimmed);
            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return trimmed;
        }

        if (root.ValueKind != JsonValueKind.Array)
            return trimmed;

        var entries = root.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.Object)
            .Select(e => (Job: ReadString(e, "job").Trim(), Text: ReadString(e, "text").Trim()))
            .Where(e => e.Text.Length > 0)
            // Without a heading only the notes before the first one are read as the most recent job's.
            .OrderBy(e => e.Job.Length > 0);
        var builder = new StringBuilder();
        foreach (var (job, text) in entries)
        {
            if (builder.Length > 0)
                builder.Append("\n\n");
            if (job.Length > 0)
                builder.Append("## ").Append(job).Append('\n');
            builder.Append(text);
        }

        return builder.ToString();
    }

    private static string ReadString(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
}
