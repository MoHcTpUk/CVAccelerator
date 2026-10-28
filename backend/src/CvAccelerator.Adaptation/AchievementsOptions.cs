namespace CvAccelerator.Adaptation;

/// <summary>Configuration section "Achievements".</summary>
public sealed class AchievementsOptions
{
    public const string SectionName = "Achievements";

    /// <summary>
    /// File with the user's achievements a job gets when the «Достижения по работе» field is empty; "~" is the home
    /// directory, a relative path is relative to the application. Empty — no default.
    /// </summary>
    public string DefaultFile { get; set; } = "";
}
