using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Rendering;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Core.Pipeline;

/// <summary>Typed artifact identifier. Keys are equal when their names are equal.</summary>
public abstract class ArtifactKey : IEquatable<ArtifactKey>
{
    private protected ArtifactKey(string name, Type valueType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        ValueType = valueType;
    }

    public string Name { get; }

    public Type ValueType { get; }

    public bool Equals(ArtifactKey? other) =>
        other is not null && string.Equals(Name, other.Name, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as ArtifactKey);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Name);

    public override string ToString() => Name;

    public static bool operator ==(ArtifactKey? left, ArtifactKey? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(ArtifactKey? left, ArtifactKey? right) => !(left == right);
}

public sealed class ArtifactKey<T> : ArtifactKey where T : notnull
{
    public ArtifactKey(string name)
        : base(name, typeof(T))
    {
    }
}

public static class ArtifactKeys
{
    public static readonly ArtifactKey<JobKeywords> JobKeywords = new("job-keywords");

    /// <summary>The user's choice of vacancy skills; absent when the job runs without a choice.</summary>
    public static readonly ArtifactKey<SkillSelection> SkillSelection = new("skill-selection");

    /// <summary>Unselected skills left in the CV by the last step that changed it (<see cref="SkillSelectionGuard"/>).</summary>
    public static readonly ArtifactKey<IReadOnlyList<SkillViolation>> SkillViolations = new("skill-violations");
    public static readonly ArtifactKey<CvDocument> AdaptedCv = new("adapted-cv");
    public static readonly ArtifactKey<AtsScoreResult> AtsScore = new("ats-score");
    public static readonly ArtifactKey<LatexDocument> Latex = new("latex");
    public static readonly ArtifactKey<byte[]> Pdf = new("pdf");
}
