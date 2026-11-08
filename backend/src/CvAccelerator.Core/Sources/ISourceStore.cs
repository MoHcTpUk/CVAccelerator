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
    /// <summary>All sources, in the order the user arranged them.</summary>
    Task<IReadOnlyList<SourceRecord>> ListAsync(CancellationToken ct = default);

    /// <summary>Adds a source to the end of the list.</summary>
    Task<SourceRecord> AddAsync(SourceValues values, CancellationToken ct = default);

    /// <summary>Arranges the sources in the order of <paramref name="ids"/>.</summary>
    /// <param name="ids">Ids of all the sources, each once.</param>
    /// <returns>False, with nothing changed, if <paramref name="ids"/> are not exactly the existing sources.</returns>
    Task<bool> ReorderAsync(IReadOnlyList<long> ids, CancellationToken ct = default);

    /// <returns>The updated source, or null if there is no such source.</returns>
    Task<SourceRecord?> UpdateAsync(long id, SourceValues values, CancellationToken ct = default);

    /// <returns>False if there is no such source.</returns>
    Task<bool> DeleteAsync(long id, CancellationToken ct = default);
}
