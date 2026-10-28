namespace CvAccelerator.Core.UserTexts;

/// <summary>
/// Texts the user edits in the UI and keeps between jobs, by key (<see cref="UserTextKeys"/>): the base CV, the
/// achievements and the edits of the AI prompts. Kept in the application database.
/// </summary>
public interface IUserTextStore
{
    /// <returns>The saved text, or null if there is none.</returns>
    Task<string?> GetAsync(string key, CancellationToken ct = default);

    /// <summary>Creates or replaces the text.</summary>
    Task SaveAsync(string key, string text, CancellationToken ct = default);

    /// <returns>False if there was no text.</returns>
    Task<bool> DeleteAsync(string key, CancellationToken ct = default);
}

public static class UserTextKeys
{
    /// <summary>The base CV, JSON Resume as the user wrote it.</summary>
    public const string BaseCv = "base-cv";

    /// <summary>The user's notes on achievements and completed tasks («Достижения по работе»).</summary>
    public const string Achievements = "achievements";

    /// <summary>The user's text of an AI prompt; none — the prompt uses its built-in default.</summary>
    public static string Prompt(string promptId)
    {
        ArgumentException.ThrowIfNullOrEmpty(promptId);
        return "prompt:" + promptId;
    }
}
