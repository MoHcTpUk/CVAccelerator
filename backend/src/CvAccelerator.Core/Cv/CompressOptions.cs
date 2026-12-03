namespace CvAccelerator.Core.Cv;

/// <summary>
/// Configuration section "Adaptation:Compress": the limit of visible characters (<see cref="CvTextLength"/>) of a
/// one-page CV and how hard an LLM tries to fit an adapted or refined CV into it.
/// </summary>
public sealed class CompressOptions
{
    public const string SectionName = "Adaptation:Compress";

    public const int DefaultMaxChars = 4000;

    /// <summary>Limit of visible characters; applies only to jobs that keep the CV to one page.</summary>
    public int MaxChars { get; set; } = DefaultMaxChars;

    /// <summary>LLM calls per compression, at least one.</summary>
    public int MaxAttempts { get; set; } = 2;
}
