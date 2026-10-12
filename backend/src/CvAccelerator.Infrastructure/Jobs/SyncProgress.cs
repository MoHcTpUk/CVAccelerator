namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>
/// Invokes the handler synchronously on the reporting thread. Unlike <see cref="Progress{T}"/>, reports are never
/// reordered (a step's "Succeeded" cannot overtake its "Started").
/// </summary>
public sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}
