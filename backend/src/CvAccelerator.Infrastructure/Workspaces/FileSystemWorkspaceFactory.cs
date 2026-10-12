using CvAccelerator.Core.IO;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Workspaces;

public sealed partial class FileSystemWorkspaceFactory : IWorkspaceFactory
{
    private readonly WorkspaceOptions _options;
    private readonly ILogger<FileSystemWorkspaceFactory> _logger;

    public FileSystemWorkspaceFactory(IOptions<WorkspaceOptions> options, ILogger<FileSystemWorkspaceFactory> logger)
    {
        _options = options.Value;
        _logger = logger;
        RootDirectory = ResolveRoot(_options.Root);
    }

    public string RootDirectory { get; }

    public Task<IJobWorkspace> CreateAsync(JobId jobId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var directory = Directory.CreateDirectory(Path.Combine(RootDirectory, jobId.Value.ToString("N")));
        LogCreated(jobId, directory.FullName);

        return Task.FromResult<IJobWorkspace>(new JobWorkspace(directory, _options.KeepWorkDirs, this));
    }

    internal static string ResolveRoot(string? root) =>
        string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Path.GetTempPath(), "cv-accelerator", "jobs")
            : PathResolver.Resolve(root);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Created workspace for job {JobId} at {Path}")]
    private partial void LogCreated(JobId jobId, string path);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Keeping workspace {Path}")]
    private partial void LogKept(string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to delete workspace {Path}")]
    private partial void LogDeleteFailed(string path, Exception exception);

    private sealed class JobWorkspace(DirectoryInfo directory, bool keep, FileSystemWorkspaceFactory owner) : IJobWorkspace
    {
        private int _disposed;

        public DirectoryInfo Directory { get; } = directory;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return ValueTask.CompletedTask;

            if (keep)
            {
                owner.LogKept(Directory.FullName);
                return ValueTask.CompletedTask;
            }

            try
            {
                Directory.Refresh();
                if (Directory.Exists)
                    Directory.Delete(recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                owner.LogDeleteFailed(Directory.FullName, ex);
            }

            return ValueTask.CompletedTask;
        }
    }
}
