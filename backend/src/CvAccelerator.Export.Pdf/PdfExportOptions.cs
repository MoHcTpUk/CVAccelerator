namespace CvAccelerator.Export.Pdf;

/// <summary>Configuration section "Latex:Tectonic".</summary>
public sealed class TectonicOptions
{
    public const string SectionName = "Latex:Tectonic";

    /// <summary>Tectonic executable: a name looked up in PATH or a path.</summary>
    public string ExecutablePath { get; set; } = "tectonic";

    /// <summary>Package cache directory (TECTONIC_CACHE_DIR); empty — Tectonic's default.</summary>
    public string CacheDirectory { get; set; } = "";

    /// <summary>Pass --only-cached: never download packages (requires a warmed-up cache).</summary>
    public bool OnlyCached { get; set; }

    public TimeSpan CompileTimeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Compile a small template document in the background on startup to warm up the package cache.</summary>
    public bool WarmUpOnStartup { get; set; } = true;
}

/// <summary>Configuration section "Latex:Fit".</summary>
public sealed class FitOptions
{
    public const string SectionName = "Latex:Fit";

    /// <summary>
    /// Hard limit of compilations per fit, including the first one. Worst case: 7 (densifying ladder) + 4 (refining
    /// between the last two-page and the first one-page layout) + 1 (vertical justification).
    /// </summary>
    public int MaxAttempts { get; set; } = 12;

    /// <summary>
    /// Target page fill (share of the text area height) after densifying, in (0, 1]: refining stops once it is
    /// reached, and vertical justification is applied only from it on.
    /// </summary>
    public double TargetFill { get; set; } = 0.95;
}
