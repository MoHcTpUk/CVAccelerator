using System.Text;
using System.Text.RegularExpressions;
using CvAccelerator.Core.IO;
using CvAccelerator.Core.Prompts;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Prompts;

/// <summary>
/// The user's prompt texts as <c>&lt;id&gt;.md</c> files in <see cref="PromptsOptions.Directory"/>, created on the first save.
/// A file is replaced atomically: written next to it, then moved over it.
/// </summary>
public sealed partial class FilePromptStore(IOptions<PromptsOptions> options) : IPromptStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public string DirectoryPath { get; } = PathResolver.Resolve(options.Value.Directory);

    public async Task<string?> GetAsync(string promptId, CancellationToken ct = default)
    {
        try
        {
            return await File.ReadAllTextAsync(PathOf(promptId), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    public async Task SaveAsync(string promptId, string text, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(text);

        var path = PathOf(promptId);
        Directory.CreateDirectory(DirectoryPath);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text, Utf8NoBom, ct).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public Task<bool> ResetAsync(string promptId, CancellationToken ct = default)
    {
        var path = PathOf(promptId);
        if (!File.Exists(path))
            return Task.FromResult(false);

        File.Delete(path);
        return Task.FromResult(true);
    }

    private string PathOf(string promptId)
    {
        if (string.IsNullOrEmpty(promptId) || !PromptId().IsMatch(promptId))
            throw new ArgumentException($"'{promptId}' is not a valid prompt id.", nameof(promptId));
        return Path.Combine(DirectoryPath, promptId + ".md");
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex PromptId();
}
