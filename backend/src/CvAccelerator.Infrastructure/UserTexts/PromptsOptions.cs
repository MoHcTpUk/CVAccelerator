namespace CvAccelerator.Infrastructure.UserTexts;

/// <summary>Configuration section "Prompts".</summary>
public sealed class PromptsOptions
{
    public const string SectionName = "Prompts";

    /// <summary>
    /// Folder where the user's prompt texts were kept as <c>&lt;id&gt;.md</c> before the database; they are moved to the
    /// database on startup (<see cref="LegacyFileImporter"/>). "~" is the home directory, a relative path is relative
    /// to the application.
    /// </summary>
    public string Directory { get; set; } = "~/.cv-accelerator/prompts";
}
