namespace CvAccelerator.Infrastructure.Prompts;

/// <summary>Configuration section "Prompts".</summary>
public sealed class PromptsOptions
{
    public const string SectionName = "Prompts";

    /// <summary>Folder with the user's prompt texts; "~" is the home directory, a relative path is relative to the application.</summary>
    public string Directory { get; set; } = "~/.cv-accelerator/prompts";
}
