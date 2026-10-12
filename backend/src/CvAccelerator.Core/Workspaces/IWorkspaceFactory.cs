using CvAccelerator.Core.Jobs;

namespace CvAccelerator.Core.Workspaces;

/// <summary>Temporary working directory of a job. Disposing removes it (unless configured otherwise).</summary>
public interface IJobWorkspace : IAsyncDisposable
{
    DirectoryInfo Directory { get; }
}

public interface IWorkspaceFactory
{
    Task<IJobWorkspace> CreateAsync(JobId jobId, CancellationToken ct = default);
}
