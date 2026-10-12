namespace CvAccelerator.Core.Pipeline;

/// <summary>Configuration section "Pipeline".</summary>
public sealed class PipelineOptions
{
    public const string SectionName = "Pipeline";

    public static readonly IReadOnlyList<string> DefaultRequiredArtifacts = ["pdf"];

    // Lists must stay empty here: the configuration binder appends to initial items.
    // Defaults are applied by PostConfigure in AddCvCore.
    public List<string> Steps { get; set; } = [];

    public List<string> RequiredArtifacts { get; set; } = [];
}
