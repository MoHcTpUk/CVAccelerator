using System.Globalization;
using CvAccelerator.Core.Sources;
using CvAccelerator.Infrastructure.Database;
using Dapper;

namespace CvAccelerator.Infrastructure.Sources;

/// <summary>
/// Vacancy sources in PostgreSQL (<see cref="PostgresDatabase"/>): table <c>sources</c>, the day is <c>date</c> and is
/// exchanged with the database as <c>yyyy-MM-dd</c> text.
/// </summary>
public sealed class PostgresSourceStore(PostgresDatabase database) : ISourceStore
{
    private const string DateFormat = "yyyy-MM-dd";

    private const string Columns =
        "id AS Id, name AS Name, to_char(last_checked_on, 'YYYY-MM-DD') AS LastCheckedOn, comment AS Comment";

    public async Task<IReadOnlyList<SourceRecord>> ListAsync(CancellationToken ct = default)
    {
        await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            $"SELECT {Columns} FROM sources ORDER BY sort_order, id",
            cancellationToken: ct)).ConfigureAwait(false);
        return [.. rows.Select(r => r.ToRecord())];
    }

    public async Task<SourceRecord> AddAsync(SourceValues values, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(values);

        await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
        var row = await connection.QuerySingleAsync<Row>(new CommandDefinition(
            $"""
            INSERT INTO sources (name, last_checked_on, comment, sort_order)
            VALUES (@Name, CAST(@LastCheckedOn AS date), @Comment, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM sources))
            RETURNING {Columns}
            """,
            new { values.Name, LastCheckedOn = FormatDate(values.LastCheckedOn), values.Comment },
            cancellationToken: ct)).ConfigureAwait(false);
        return row.ToRecord();
    }

    public async Task<SourceRecord?> UpdateAsync(long id, SourceValues values, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(values);

        await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"""
            UPDATE sources SET name = @Name, last_checked_on = CAST(@LastCheckedOn AS date), comment = @Comment
            WHERE id = @id
            RETURNING {Columns}
            """,
            new { id, values.Name, LastCheckedOn = FormatDate(values.LastCheckedOn), values.Comment },
            cancellationToken: ct)).ConfigureAwait(false);
        return row?.ToRecord();
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken ct = default)
    {
        await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
        var deleted = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM sources WHERE id = @id",
            new { id },
            cancellationToken: ct)).ConfigureAwait(false);
        return deleted > 0;
    }

    public async Task<bool> ReorderAsync(IReadOnlyList<long> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        var existing = await connection.QueryAsync<long>(new CommandDefinition(
            "SELECT id FROM sources FOR UPDATE",
            transaction: transaction,
            cancellationToken: ct)).ConfigureAwait(false);
        if (!existing.ToHashSet().SetEquals(ids))
            return false;

        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE sources AS s SET sort_order = o.place
            FROM unnest(@ids) WITH ORDINALITY AS o(id, place)
            WHERE s.id = o.id
            """,
            new { ids = ids.ToArray() },
            transaction,
            cancellationToken: ct)).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return true;
    }

    private static string? FormatDate(DateOnly? value) => value?.ToString(DateFormat, CultureInfo.InvariantCulture);

    private sealed class Row
    {
        public long Id { get; init; }
        public string Name { get; init; } = "";
        public string? LastCheckedOn { get; init; }
        public string? Comment { get; init; }

        public SourceRecord ToRecord() => new(
            Id,
            Name,
            LastCheckedOn is null ? null : DateOnly.ParseExact(LastCheckedOn, DateFormat, CultureInfo.InvariantCulture),
            Comment);
    }
}
