using System.Globalization;
using System.Runtime.CompilerServices;
using CvAccelerator.Core.Applications;
using Dapper;
using Microsoft.Data.Sqlite;

namespace CvAccelerator.Infrastructure.Applications;

/// <summary>
/// Reads the history of the former SQLite store (schema versions 1–5 in <c>PRAGMA user_version</c>; columns added
/// later get their defaults) for the import into <see cref="PostgresApplicationStore"/>. The file is opened read-only.
/// </summary>
internal static class SqliteApplicationReader
{
    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

    /// <summary>Columns added after schema v1: name, property and the value for older files.</summary>
    private static readonly (string Name, string Alias, string Default)[] OptionalColumns =
    [
        ("comment", "Comment", "NULL"),
        ("color", "Color", "NULL"),
        ("is_favorite", "IsFavorite", "0"),
        ("is_rejected", "IsRejected", "0"),
        ("is_answered", "IsAnswered", "0"),
        // Applications made before providers existed all went through Orca.
        ("provider_id", "ProviderId", "'orca'"),
    ];

    public sealed record ImportedApplication(
        long Id, NewApplication Application, string? Color, bool IsFavorite, bool IsRejected, bool IsAnswered);

    public static async IAsyncEnumerable<ImportedApplication> ReadAsync(
        string path, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);

        var existing = (await connection.QueryAsync<string>(new CommandDefinition(
                "SELECT name FROM pragma_table_info('applications')", cancellationToken: ct)).ConfigureAwait(false))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (existing.Count == 0)
            yield break;

        var optional = string.Join(", ", OptionalColumns.Select(c =>
            $"{(existing.Contains(c.Name) ? c.Name : c.Default)} AS {c.Alias}"));
        // Unbuffered: PDFs are read one row at a time.
        var rows = connection.QueryUnbufferedAsync<Row>(
            $"""
            SELECT id AS Id, job_id AS JobId, company_name AS CompanyName, vacancy_url AS VacancyUrl,
                   vacancy_text AS VacancyText, agent_id AS AgentId, model_id AS ModelId, adapted_at AS AdaptedAt,
                   submitted_at AS SubmittedAt, cv_json AS CvJson, pdf AS Pdf, pdf_file_name AS PdfFileName,
                   {optional}
            FROM applications ORDER BY id
            """);

        await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
        {
            yield return new ImportedApplication(
                row.Id,
                new NewApplication(
                    row.JobId, row.CompanyName, row.VacancyUrl, row.VacancyText, row.ProviderId, row.AgentId,
                    row.ModelId, ParseDate(row.AdaptedAt), ParseDate(row.SubmittedAt), row.PdfFileName, row.CvJson,
                    row.Pdf, row.Comment),
                string.IsNullOrEmpty(row.Color) ? null : row.Color,
                row.IsFavorite, row.IsRejected, row.IsAnswered);
        }
    }

    private static DateTimeOffset ParseDate(string value) =>
        DateTimeOffset.ParseExact(value, DateFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private sealed class Row
    {
        public long Id { get; init; }
        public string JobId { get; init; } = "";
        public string? CompanyName { get; init; }
        public string? VacancyUrl { get; init; }
        public string VacancyText { get; init; } = "";
        public string? AgentId { get; init; }
        public string ModelId { get; init; } = "";
        public string AdaptedAt { get; init; } = "";
        public string SubmittedAt { get; init; } = "";
        public string CvJson { get; init; } = "";
        public byte[] Pdf { get; init; } = [];
        public string PdfFileName { get; init; } = "";
        public string? Comment { get; init; }
        public string? Color { get; init; }
        public bool IsFavorite { get; init; }
        public bool IsRejected { get; init; }
        public bool IsAnswered { get; init; }
        public string ProviderId { get; init; } = "";
    }
}
