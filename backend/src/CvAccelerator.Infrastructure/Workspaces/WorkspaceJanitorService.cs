using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Workspaces;

/// <summary>On startup removes job directories left over from previous runs and older than OrphanMaxAge.</summary>
public sealed partial class WorkspaceJanitorService(
    IOptions<WorkspaceOptions> options,
    TimeProvider timeProvider,
    ILogger<WorkspaceJanitorService> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        DeleteOrphans();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public int DeleteOrphans()
    {
        var root = new DirectoryInfo(FileSystemWorkspaceFactory.ResolveRoot(options.Value.Root));
        if (!root.Exists)
            return 0;

        var threshold = timeProvider.GetUtcNow().UtcDateTime - options.Value.OrphanMaxAge;
        var deleted = 0;

        foreach (var directory in root.EnumerateDirectories())
        {
            if (directory.LastWriteTimeUtc >= threshold)
                continue;

            try
            {
                directory.Delete(recursive: true);
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogDeleteFailed(directory.FullName, ex);
            }
        }

        if (deleted > 0)
            LogDeleted(deleted, root.FullName);

        return deleted;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} orphaned workspace(s) under {Root}")]
    private partial void LogDeleted(int count, string root);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to delete orphaned workspace {Path}")]
    private partial void LogDeleteFailed(string path, Exception exception);
}
