using System.Text.Json;
using CvAccelerator.Core.Applications;
using CvAccelerator.Core.Scoring;
using CvAccelerator.Infrastructure.Database;
using Dapper;
using Npgsql;

namespace CvAccelerator.Infrastructure.Applications;

/// <summary>
/// Application history in PostgreSQL (<see cref="PostgresDatabase"/>): table <c>applications</c>, a pooled connection
/// per operation. Dates are <c>timestamptz</c>.
/// </summary>
public sealed class PostgresApplicationStore(PostgresDatabase database) : IApplicationStore
{
    private const string Columns = """
        id AS Id, job_id AS JobId, company_name AS CompanyName, vacancy_url AS VacancyUrl,
        vacancy_text AS VacancyText, provider_id AS ProviderId, agent_id AS AgentId, model_id AS ModelId,
        adapted_at AS AdaptedAt, submitted_at AS SubmittedAt, pdf_file_name AS PdfFileName,
        comment AS Comment, color AS Color, is_favorite AS IsFavorite, is_rejected AS IsRejected,
        is_answered AS IsAnswered, is_ignored AS IsIgnored, ats_details::text AS AtsDetails,
        pdf IS NOT NULL AS HasPdf, cv_json IS NOT NULL AS HasCv
        """;

    public Task InitializeAsync(CancellationToken ct = default) => database.InitializeAsync(ct);

    public async Task<long> AddAsync(NewApplication application, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(application);

        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        try
        {
            return await InsertAsync(connection, application, isFavorite: false, isRejected: false, isAnswered: false,
                color: null, ct).ConfigureAwait(false);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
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
                is_ignored = CASE WHEN @ClearIgnored THEN false ELSE is_ignored END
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

    public async Task<ApplicationRecord?> ReplacePdfAsync(
        long id, byte[] pdf, string pdfFileName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentException.ThrowIfNullOrWhiteSpace(pdfFileName);

        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"UPDATE applications SET pdf = @pdf, pdf_file_name = @pdfFileName WHERE id = @id RETURNING {Columns}",
            new { id, pdf, pdfFileName },
            cancellationToken: ct)).ConfigureAwait(false);
        return row?.ToRecord();
    }

    public async Task<ApplicationRecord?> ReplaceCvJsonAsync(long id, string cvJson, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cvJson);

        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"UPDATE applications SET cv_json = @cvJson WHERE id = @id RETURNING {Columns}",
            new { id, cvJson },
            cancellationToken: ct)).ConfigureAwait(false);
        return row?.ToRecord();
    }

    public async Task<int> MarkIgnoredAsync(DateTimeOffset submittedBefore, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE applications SET is_ignored = true
            WHERE submitted_at < @SubmittedBefore AND NOT is_answered AND NOT is_rejected AND NOT is_ignored
            """,
            new { SubmittedBefore = submittedBefore.ToUniversalTime() },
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

    private Task<NpgsqlConnection> OpenAsync(CancellationToken ct) => database.OpenAsync(ct);

    private static Task<long> InsertAsync(
        NpgsqlConnection connection, NewApplication application, bool isFavorite, bool isRejected, bool isAnswered,
        string? color, CancellationToken ct) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            INSERT INTO applications (job_id, company_name, vacancy_url, vacancy_text, provider_id, agent_id,
                                      model_id, adapted_at, submitted_at, cv_json, pdf, pdf_file_name, comment,
                                      color, is_favorite, is_rejected, is_answered, ats_score, ats_score_base,
                                      ats_details)
            VALUES (@JobId, @CompanyName, @VacancyUrl, @VacancyText, @ProviderId, @AgentId, @ModelId, @AdaptedAt,
                    @SubmittedAt, @CvJson, @Pdf, @PdfFileName, @Comment, @Color, @IsFavorite, @IsRejected, @IsAnswered,
                    @AtsScore, @AtsScoreBase, CAST(@AtsDetails AS jsonb))
            RETURNING id
            """,
            new
            {
                application.JobId,
                application.CompanyName,
                application.VacancyUrl,
                application.VacancyText,
                application.ProviderId,
                AgentId = NullIfEmpty(application.AgentId),
                application.ModelId,
                // timestamptz takes only UTC offsets.
                AdaptedAt = application.AdaptedAt.ToUniversalTime(),
                SubmittedAt = application.SubmittedAt.ToUniversalTime(),
                application.CvJson,
                application.Pdf,
                application.PdfFileName,
                Comment = NullIfEmpty(application.Comment),
                Color = color,
                IsFavorite = isFavorite,
                IsRejected = isRejected,
                IsAnswered = isAnswered,
                AtsScore = application.AtsScore?.Overall,
                AtsScoreBase = application.AtsScore?.BaseOverall,
                AtsDetails = application.AtsScore is { } score ? JsonSerializer.Serialize(score, JsonSerializerOptions.Web) : null,
            },
            cancellationToken: ct));

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private sealed class Row
    {
        public long Id { get; init; }
        public string JobId { get; init; } = "";
        public string? CompanyName { get; init; }
        public string? VacancyUrl { get; init; }
        public string VacancyText { get; init; } = "";
        public string ProviderId { get; init; } = "";
        public string? AgentId { get; init; }
        public string ModelId { get; init; } = "";
        public DateTime AdaptedAt { get; init; }
        public DateTime SubmittedAt { get; init; }
        public string PdfFileName { get; init; } = "";
        public string? Comment { get; init; }
        public string? Color { get; init; }
        public bool IsFavorite { get; init; }
        public bool IsRejected { get; init; }
        public bool IsAnswered { get; init; }
        public bool IsIgnored { get; init; }
        public string? AtsDetails { get; init; }
        public bool HasPdf { get; init; }
        public bool HasCv { get; init; }

        public ApplicationRecord ToRecord() => new(
            Id, JobId, CompanyName, VacancyUrl, VacancyText, ProviderId, NullIfEmpty(AgentId), ModelId,
            ToUtc(AdaptedAt), ToUtc(SubmittedAt), PdfFileName, Comment, Color, IsFavorite, IsRejected, IsAnswered,
            IsIgnored, AtsDetails is null ? null : JsonSerializer.Deserialize<AtsScoreResult>(AtsDetails, JsonSerializerOptions.Web),
            HasPdf, HasCv);

        // Npgsql reads timestamptz as a UTC DateTime.
        private static DateTimeOffset ToUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }
}
