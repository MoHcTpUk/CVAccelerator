namespace CvAccelerator.Infrastructure.Applications;

/// <summary>Configuration section "Applications": the application database.</summary>
public sealed class ApplicationsOptions
{
    public const string SectionName = "Applications";

    /// <summary>
    /// PostgreSQL connection string (Npgsql) of the database that keeps the application history and the user's texts
    /// (base CV, achievements, prompt edits).
    /// Empty — host, port, database, login and password come from the <c>PG*</c> variables (set from <c>.env</c>, see
    /// <c>POSTGRES_*</c> there), or <c>.pgpass</c>.
    /// </summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>
    /// An application submitted longer ago than this, neither answered nor rejected, is marked ignored
    /// («Проигнорировали») by <see cref="IgnoredApplicationsService"/>.
    /// </summary>
    public TimeSpan IgnoredAfter { get; set; } = TimeSpan.FromDays(14);

    /// <summary>How often <see cref="IgnoredApplicationsService"/> marks ignored applications.</summary>
    public TimeSpan IgnoredCheckInterval { get; set; } = TimeSpan.FromHours(1);
}
