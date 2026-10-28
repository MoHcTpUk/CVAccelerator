using CvAccelerator.Core.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Adaptation;

/// <summary>
/// The achievements a job gets when the user leaves the field empty: the text of
/// <see cref="AchievementsOptions.DefaultFile"/>, read for every job so that edits of the file apply without a restart.
/// </summary>
public sealed partial class DefaultAchievements(IOptions<AchievementsOptions> options, ILogger<DefaultAchievements> logger)
{
    /// <summary>The file's text; empty when no file is configured or it does not exist.</summary>
    public async Task<string> ReadAsync(CancellationToken ct)
    {
        var file = options.Value.DefaultFile;
        if (string.IsNullOrWhiteSpace(file))
            return "";

        var path = PathResolver.Resolve(file);
        try
        {
            return (await File.ReadAllTextAsync(path, ct).ConfigureAwait(false)).Trim();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            LogMissing(path);
            return "";
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Achievements:DefaultFile {Path} not found: the job gets no achievements")]
    private partial void LogMissing(string path);
}
