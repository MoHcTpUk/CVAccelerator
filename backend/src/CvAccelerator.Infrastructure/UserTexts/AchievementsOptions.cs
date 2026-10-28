namespace CvAccelerator.Infrastructure.UserTexts;

/// <summary>Configuration section "Achievements".</summary>
public sealed class AchievementsOptions
{
    public const string SectionName = "Achievements";

    /// <summary>
    /// File with the user's achievements, used before they were kept in the database: moved there on startup while the
    /// database has none (<see cref="LegacyFileImporter"/>). "~" is the home directory, a relative path is relative to
    /// the application. Empty — nothing to move.
    /// </summary>
    public string DefaultFile { get; set; } = "";
}
