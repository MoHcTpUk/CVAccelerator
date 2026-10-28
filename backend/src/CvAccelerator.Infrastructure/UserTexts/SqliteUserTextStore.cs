using CvAccelerator.Core.UserTexts;
using CvAccelerator.Infrastructure.Database;
using Dapper;

namespace CvAccelerator.Infrastructure.UserTexts;

/// <summary>The user's texts in SQLite (<see cref="SqliteDatabase"/>): table <c>user_texts</c>, a row per key.</summary>
public sealed class SqliteUserTextStore(SqliteDatabase database) : IUserTextStore
{
    public async Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT text FROM user_texts WHERE key = @key",
            new { key },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    public async Task SaveAsync(string key, string text, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(text);

        await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO user_texts (key, text) VALUES (@key, @text)
            ON CONFLICT (key) DO UPDATE SET text = excluded.text, updated_at = CURRENT_TIMESTAMP
            """,
            new { key, text },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(string key, CancellationToken ct = default)
    {
        await using var connection = await database.OpenAsync(ct).ConfigureAwait(false);
        var deleted = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM user_texts WHERE key = @key",
            new { key },
            cancellationToken: ct)).ConfigureAwait(false);
        return deleted > 0;
    }
}
