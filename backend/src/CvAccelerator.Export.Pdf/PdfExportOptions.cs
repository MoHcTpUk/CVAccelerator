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

    /// <summary>Hard limit of compilations per fit, including the first one.</summary>
    public int MaxAttempts { get; set; } = 10;
}
