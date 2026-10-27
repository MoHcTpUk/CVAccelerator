namespace CvAccelerator.Infrastructure.Applications;

/// <summary>Configuration section "Applications".</summary>
public sealed class ApplicationsOptions
{
    public const string SectionName = "Applications";

    /// <summary>Which database keeps the application history.</summary>
    public ApplicationDatabase Database { get; set; } = ApplicationDatabase.PostgreSql;

    /// <summary>
    /// PostgreSQL connection string (Npgsql), used when <see cref="Database"/> is <see cref="ApplicationDatabase.PostgreSql"/>.
    /// Empty — host, port, database, login and password come from the <c>PG*</c> variables (set from <c>.env</c>, see
    /// <c>POSTGRES_*</c> there), or <c>.pgpass</c>.
    /// </summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>
    /// SQLite file, used when <see cref="Database"/> is <see cref="ApplicationDatabase.Sqlite"/>; created if missing.
    /// "~" is the home directory, a relative path is relative to the application.
    /// </summary>
    public string SqlitePath { get; set; } = "~/.cv-accelerator/applications.db";
}

public enum ApplicationDatabase
{
    PostgreSql,
    Sqlite,
}
