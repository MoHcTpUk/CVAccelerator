using System.Globalization;
using CvAccelerator.Core.Applications;
using CvAccelerator.Infrastructure.Database;
using Dapper;
using Microsoft.Data.Sqlite;

namespace CvAccelerator.Infrastructure.Applications;

/// <summary>
/// Application history in SQLite (<see cref="SqliteDatabase"/>): table <c>applications</c>, a connection per
/// operation. Dates are stored as ISO 8601 UTC text.
/// </summary>
public sealed class SqliteApplicationStore(SqliteDatabase database) : IApplicationStore
{
    private const int SqliteConstraintError = 19;

    private const string Columns = """
        id AS Id, job_id AS JobId, company_name AS CompanyName, vacancy_url AS VacancyUrl,
        vacancy_text AS VacancyText, provider_id AS ProviderId, agent_id AS AgentId, model_id AS ModelId,
        adapted_at AS AdaptedAt, submitted_at AS SubmittedAt, pdf_file_name AS PdfFileName,
        comment AS Comment, color AS Color, is_favorite AS IsFavorite, is_rejected AS IsRejected,
        is_answered AS IsAnswered, is_ignored AS IsIgnored
        """;

    public Task InitializeAsync(CancellationToken ct = default) => database.InitializeAsync(ct);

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
                is_answered = COALESCE(@IsAnswered, is_answered),
                is_ignored = CASE WHEN @ClearIgnored THEN 0 ELSE is_ignored END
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
                // An answer or a rejection is a reply, so the application is no longer ignored.
                ClearIgnored = update.IsAnswered == true || update.IsRejected == true,
            },
            cancellationToken: ct)).ConfigureAwait(false);
        return row?.ToRecord();
    }

    public async Task<int> MarkIgnoredAsync(DateTimeOffset submittedBefore, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE applications SET is_ignored = 1
            WHERE submitted_at < @SubmittedBefore AND is_answered = 0 AND is_rejected = 0 AND is_ignored = 0
            """,
            new { SubmittedBefore = FormatDate(submittedBefore) },
            cancellationToken: ct)).ConfigureAwait(false);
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

    private Task<SqliteConnection> OpenAsync(CancellationToken ct) => database.OpenAsync(ct);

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
        public bool IsIgnored { get; init; }

        public ApplicationRecord ToRecord() => new(
            Id, JobId, CompanyName, VacancyUrl, VacancyText, ProviderId, NullIfEmpty(AgentId), ModelId,
            ParseDate(AdaptedAt), ParseDate(SubmittedAt), PdfFileName, Comment, Color, IsFavorite, IsRejected,
            IsAnswered, IsIgnored);
    }
}
