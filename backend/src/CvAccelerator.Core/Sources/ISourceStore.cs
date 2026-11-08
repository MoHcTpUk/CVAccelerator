namespace CvAccelerator.Core.Sources;

/// <summary>Where the user looks for vacancies: links, Telegram channels and the like.</summary>
/// <param name="Name">Free text: a link, a channel name, anything else.</param>
/// <param name="LastCheckedOn">The day the source was last checked, or null if it has not been yet.</param>
/// <param name="Comment">The user's note, or null.</param>
public sealed record SourceRecord(long Id, string Name, DateOnly? LastCheckedOn, string? Comment);

/// <summary>Everything the user can set on a source; an update replaces all of it.</summary>
public sealed record SourceValues(string Name, DateOnly? LastCheckedOn, string? Comment);

/// <summary>Durable list of the user's vacancy sources.</summary>
public interface ISourceStore
{
    /// <summary>All sources, in the order they were added.</summary>
    Task<IReadOnlyList<SourceRecord>> ListAsync(CancellationToken ct = default);

    Task<SourceRecord> AddAsync(SourceValues values, CancellationToken ct = default);

    /// <returns>The updated source, or null if there is no such source.</returns>
    Task<SourceRecord?> UpdateAsync(long id, SourceValues values, CancellationToken ct = default);

    /// <returns>False if there is no such source.</returns>
    Task<bool> DeleteAsync(long id, CancellationToken ct = default);
}
