using CvAccelerator.Core.IO;
using CvAccelerator.Infrastructure.Applications;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Database;

/// <summary>
/// The application database in a SQLite file (<see cref="ApplicationsOptions.SqlitePath"/>): the application history and
/// the user's texts. Hands out a new connection per operation; the file and its schema are created or migrated on the
/// first use.
/// </summary>
public sealed class SqliteDatabase
{
    /// <summary>Schema version kept in <c>PRAGMA user_version</c>; raise it with a migration in <see cref="MigrateAsync"/>.</summary>
    public const int SchemaVersion = 7;

    private readonly string _connectionString;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private volatile bool _initialized;

    public SqliteDatabase(IOptions<ApplicationsOptions> options)
    {
        DatabasePath = PathResolver.Resolve(options.Value.SqlitePath);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
        }.ToString();
    }

    public string DatabasePath { get; }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (_initialized)
            return;

        await _initLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_initialized)
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(ct).ConfigureAwait(false);
            await MigrateAsync(connection, ct).ConfigureAwait(false);
            _initialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    /// <summary>An open connection to the initialized database.</summary>
    public async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        await InitializeAsync(ct).ConfigureAwait(false);
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(ct).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task MigrateAsync(SqliteConnection connection, CancellationToken ct)
    {
        var version = await connection.ExecuteScalarAsync<long>(new CommandDefinition("PRAGMA user_version", cancellationToken: ct))
            .ConfigureAwait(false);
        if (version > SchemaVersion)
        {
            throw new InvalidOperationException(
                $"Application database schema version {version} is newer than supported ({SchemaVersion}).");
        }

        await connection.ExecuteAsync(new CommandDefinition("PRAGMA journal_mode = WAL", cancellationToken: ct))
            .ConfigureAwait(false);

        if (version < 1)
        {
            await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                CREATE TABLE IF NOT EXISTS applications (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    job_id TEXT NOT NULL UNIQUE,
                    company_name TEXT NULL,
                    vacancy_url TEXT NULL,
                    vacancy_text TEXT NOT NULL,
                    agent_id TEXT NOT NULL,
                    model_id TEXT NOT NULL,
                    adapted_at TEXT NOT NULL,
                    submitted_at TEXT NOT NULL,
                    cv_json TEXT NOT NULL,
                    pdf BLOB NOT NULL,
                    pdf_file_name TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS ix_applications_submitted_at ON applications (submitted_at);
                PRAGMA user_version = 1;
                """,
                transaction: transaction,
                cancellationToken: ct)).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        if (version < 2)
        {
            await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                ALTER TABLE applications ADD COLUMN comment TEXT NULL;
                ALTER TABLE applications ADD COLUMN color TEXT NULL;
                ALTER TABLE applications ADD COLUMN is_favorite INTEGER NOT NULL DEFAULT 0;
                PRAGMA user_version = 2;
                """,
                transaction: transaction,
                cancellationToken: ct)).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        if (version < 3)
        {
            await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                ALTER TABLE applications ADD COLUMN is_rejected INTEGER NOT NULL DEFAULT 0;
                PRAGMA user_version = 3;
                """,
                transaction: transaction,
                cancellationToken: ct)).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        if (version < 4)
        {
            await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                ALTER TABLE applications ADD COLUMN is_answered INTEGER NOT NULL DEFAULT 0;
                PRAGMA user_version = 4;
                """,
                transaction: transaction,
                cancellationToken: ct)).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        if (version < 5)
        {
            // Applications made before providers existed all went through Orca.
            await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                ALTER TABLE applications ADD COLUMN provider_id TEXT NOT NULL DEFAULT 'orca';
                PRAGMA user_version = 5;
                """,
                transaction: transaction,
                cancellationToken: ct)).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        if (version < 6)
        {
            await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                CREATE TABLE user_texts (
                    key TEXT PRIMARY KEY,
                    text TEXT NOT NULL,
                    updated_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP);
                PRAGMA user_version = 6;
                """,
                transaction: transaction,
                cancellationToken: ct)).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        if (version < 7)
        {
            await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                ALTER TABLE applications ADD COLUMN is_ignored INTEGER NOT NULL DEFAULT 0;
                PRAGMA user_version = 7;
                """,
                transaction: transaction,
                cancellationToken: ct)).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
    }
}
