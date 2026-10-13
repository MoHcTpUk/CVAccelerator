namespace CvAccelerator.Infrastructure.Applications;

/// <summary>Configuration section "Applications".</summary>
public sealed class ApplicationsOptions
{
    public const string SectionName = "Applications";

    /// <summary>SQLite database file; "~" is the home directory, a relative path is relative to the application.</summary>
    public string DatabasePath { get; set; } = "~/.cv-accelerator/applications.db";
}
