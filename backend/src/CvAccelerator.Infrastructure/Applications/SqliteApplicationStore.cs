using System.Globalization;
using CvAccelerator.Core.Applications;
using CvAccelerator.Core.IO;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Applications;

/// <summary>
/// Application history in a SQLite file (<see cref="ApplicationsOptions.DatabasePath"/>). A connection per operation;
/// the schema is created on the first use. Dates are stored as ISO 8601 UTC text.
/// </summary>
public sealed class SqliteApplicationStore : IApplicationStore
{
    /// <summary>Schema version kept in <c>PRAGMA user_version</c>; raise it with a migration in <see cref="MigrateAsync"/>.</summary>
    public const int SchemaVersion = 5;

    private const int SqliteConstraintError = 19;

    private const string Columns = """
        id AS Id, job_id AS JobId, company_name AS CompanyName, vacancy_url AS VacancyUrl,
        vacancy_text AS VacancyText, provider_id AS ProviderId, agent_id AS AgentId, model_id AS ModelId,
        adapted_at AS AdaptedAt, submitted_at AS SubmittedAt, pdf_file_name AS PdfFileName,
        comment AS Comment, color AS Color, is_favorite AS IsFavorite, is_rejected AS IsRejected,
        is_answered AS IsAnswered
        """;

    private readonly string _connectionString;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private volatile bool _initialized;

    public SqliteApplicationStore(IOptions<ApplicationsOptions> options)
    {
        DatabasePath = PathResolver.Resolve(options.Value.DatabasePath);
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

    public async Task<long> AddAsync(NewApplication application, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(application);

        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        try
        {
            return await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                """
                INSERT INTO applications (job_id, company_name, vacancy_url, vacancy_text, provider_id, agent_id,
                                          model_id, adapted_at, submitted_at, cv_json, pdf, pdf_file_name, comment)
                VALUES (@JobId, @CompanyName, @VacancyUrl, @VacancyText, @ProviderId, @AgentId,
                        @ModelId, @AdaptedAt, @SubmittedAt, @CvJson, @Pdf, @PdfFileName, @Comment)
                RETURNING id
                """,
                new
                {
                    application.JobId,
                    application.CompanyName,
                    application.VacancyUrl,
                    application.VacancyText,
                    application.ProviderId,
                    // agent_id is NOT NULL since schema v1: a provider without agents stores "".
                    AgentId = application.AgentId ?? "",
                    application.ModelId,
                    AdaptedAt = FormatDate(application.AdaptedAt),
                    SubmittedAt = FormatDate(application.SubmittedAt),
                    application.CvJson,
                    application.Pdf,
                    application.PdfFileName,
                    Comment = NullIfEmpty(application.Comment),
                },
                cancellationToken: ct)).ConfigureAwait(false);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintError)
        {
            throw new DuplicateApplicationException(application.JobId, ex);
        }
    }

    public async Task<IReadOnlyList<ApplicationRecord>> ListAsync(CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            $"SELECT {Columns} FROM applications ORDER BY is_favorite DESC, submitted_at DESC, id DESC",
            cancellationToken: ct)).ConfigureAwait(false);
        return [.. rows.Select(r => r.ToRecord())];
    }

    public async Task<ApplicationRecord?> GetAsync(long id, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"SELECT {Columns} FROM applications WHERE id = @id",
            new { id },
            cancellationToken: ct)).ConfigureAwait(false);
        return row?.ToRecord();
    }

    public async Task<long?> FindByJobAsync(string jobId, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
            "SELECT id FROM applications WHERE job_id = @jobId",
            new { jobId },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    public async Task<byte[]?> GetPdfAsync(long id, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<byte[]?>(new CommandDefinition(
            "SELECT pdf FROM applications WHERE id = @id",
            new { id },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    public async Task<string?> GetCvJsonAsync(long id, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT cv_json FROM applications WHERE id = @id",
            new { id },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    public async Task<ApplicationRecord?> UpdateAnnotationsAsync(
        long id, ApplicationAnnotationsUpdate update, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"""
            UPDATE applications SET
                comment = CASE WHEN @SetComment THEN @Comment ELSE comment END,
                color = CASE WHEN @SetColor THEN @Color ELSE color END,
                is_favorite = COALESCE(@IsFavorite, is_favorite),
                is_rejected = COALESCE(@IsRejected, is_rejected),
                is_answered = COALESCE(@IsAnswered, is_answered)
            WHERE id = @id
            RETURNING {Columns}
            """,
            new
            {
                id,
                SetComment = update.Comment is not null,
                Comment = NullIfEmpty(update.Comment),
                SetColor = update.Color is not null,
                Color = NullIfEmpty(update.Color),
                update.IsFavorite,
                update.IsRejected,
                update.IsAnswered,
            },
            cancellationToken: ct)).ConfigureAwait(false);
        return row?.ToRecord();
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        var deleted = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM applications WHERE id = @id",
            new { id },
            cancellationToken: ct)).ConfigureAwait(false);
        return deleted > 0;
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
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
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>Fixed-width UTC text, so string order is time order.</summary>
    private static string FormatDate(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseDate(string value) =>
        DateTimeOffset.ParseExact(value, "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private sealed class Row
    {
        public long Id { get; init; }
        public string JobId { get; init; } = "";
        public string? CompanyName { get; init; }
        public string? VacancyUrl { get; init; }
        public string VacancyText { get; init; } = "";
        public string ProviderId { get; init; } = "";
        public string AgentId { get; init; } = "";
        public string ModelId { get; init; } = "";
        public string AdaptedAt { get; init; } = "";
        public string SubmittedAt { get; init; } = "";
        public string PdfFileName { get; init; } = "";
        public string? Comment { get; init; }
        public string? Color { get; init; }
        public bool IsFavorite { get; init; }
        public bool IsRejected { get; init; }
        public bool IsAnswered { get; init; }

        public ApplicationRecord ToRecord() => new(
            Id, JobId, CompanyName, VacancyUrl, VacancyText, ProviderId, NullIfEmpty(AgentId), ModelId,
            ParseDate(AdaptedAt), ParseDate(SubmittedAt), PdfFileName, Comment, Color, IsFavorite, IsRejected,
            IsAnswered);
    }
}
