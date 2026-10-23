namespace CvAccelerator.Core.Prompts;

/// <summary>
/// The user's edits of the AI prompts («Промпты» in the UI). A prompt without a saved text uses its built-in default.
/// </summary>
public interface IPromptStore
{
    /// <returns>The user's text of the prompt, or null if the default is used.</returns>
    Task<string?> GetAsync(string promptId, CancellationToken ct = default);

    /// <summary>Replaces the user's text of the prompt.</summary>
    Task SaveAsync(string promptId, string text, CancellationToken ct = default);

    /// <summary>Removes the user's text, so the prompt goes back to its default.</summary>
    /// <returns>False if the prompt had no saved text.</returns>
    Task<bool> ResetAsync(string promptId, CancellationToken ct = default);
}
