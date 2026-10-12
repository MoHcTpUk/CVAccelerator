using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace CvAccelerator.Core.Pipeline;

/// <summary>Typed storage for artifacts produced by pipeline steps.</summary>
public sealed class ArtifactBag
{
    private readonly ConcurrentDictionary<ArtifactKey, object> _values = new();

    public void Set<T>(ArtifactKey<T> key, T value) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        _values[key] = value;
    }

    public T Get<T>(ArtifactKey<T> key) where T : notnull =>
        TryGet(key, out var value)
            ? value
            : throw new InvalidOperationException($"Artifact '{key.Name}' has not been produced.");

    public bool TryGet<T>(ArtifactKey<T> key, [MaybeNullWhen(false)] out T value) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(key);

        if (_values.TryGetValue(key, out var stored) && stored is T typed)
        {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }

    public bool Contains(ArtifactKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _values.ContainsKey(key);
    }
}
