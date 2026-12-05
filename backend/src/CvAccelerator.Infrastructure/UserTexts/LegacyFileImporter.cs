using CvAccelerator.Core.IO;
using CvAccelerator.Core.UserTexts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.UserTexts;

/// <summary>
/// On startup moves the prompt edits kept in files before the database (<see cref="PromptsOptions.Directory"/>) into
/// <see cref="IUserTextStore"/>; a text the database already has wins. Each file is renamed to <c>*.md.imported</c>
/// afterwards, so a later reset of the prompt does not bring it back. File errors are logged and do not stop the start.
/// </summary>
public sealed partial class LegacyFileImporter(
    IUserTextStore store,
    IOptions<PromptsOptions> prompts,
    ILogger<LegacyFileImporter> logger) : IHostedService
{
    public const string ImportedSuffix = ".imported";

    public Task StartAsync(CancellationToken cancellationToken) => ImportPromptsAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task ImportPromptsAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(prompts.Value.Directory))
            return;

        var directory = PathResolver.Resolve(prompts.Value.Directory);
        if (!Directory.Exists(directory))
            return;

        foreach (var file in Directory.EnumerateFiles(directory, "*.md"))
        {
            var promptId = Path.GetFileNameWithoutExtension(file);
            var key = UserTextKeys.Prompt(promptId);
            try
            {
                var text = (await File.ReadAllTextAsync(file, ct).ConfigureAwait(false))
                    .Replace("\r\n", "\n", StringComparison.Ordinal);
                if (string.IsNullOrWhiteSpace(text) || await store.GetAsync(key, ct).ConfigureAwait(false) is not null)
                {
                    LogPromptSkipped(promptId, file);
                }
                else
                {
                    await store.SaveAsync(key, text, ct).ConfigureAwait(false);
                    LogPromptImported(promptId, file);
                }

                File.Move(file, file + ImportedSuffix, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogImportFailed(file, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Moved prompt {PromptId} from {Path} to the database")]
    private partial void LogPromptImported(string promptId, string path);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Prompt {PromptId} from {Path} not moved: the database already has it or the file is empty")]
    private partial void LogPromptSkipped(string promptId, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to move {Path} to the database")]
    private partial void LogImportFailed(string path, Exception exception);
}
