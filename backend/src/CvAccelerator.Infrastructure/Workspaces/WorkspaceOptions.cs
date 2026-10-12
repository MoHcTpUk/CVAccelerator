namespace CvAccelerator.Infrastructure.Workspaces;

/// <summary>Configuration section "Workspace".</summary>
public sealed class WorkspaceOptions
{
    public const string SectionName = "Workspace";

    /// <summary>Root for job directories. Empty → "&lt;temp&gt;/cv-accelerator/jobs"; supports "~" and relative paths.</summary>
    public string? Root { get; set; }

    /// <summary>Keep job directories after completion (for debugging).</summary>
    public bool KeepWorkDirs { get; set; }

    /// <summary>Directories older than this are removed on startup.</summary>
    public TimeSpan OrphanMaxAge { get; set; } = TimeSpan.FromHours(24);
}
