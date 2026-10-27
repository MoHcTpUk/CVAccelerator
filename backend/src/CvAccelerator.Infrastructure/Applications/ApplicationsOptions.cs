namespace CvAccelerator.Infrastructure.Applications;

/// <summary>Configuration section "Applications".</summary>
public sealed class ApplicationsOptions
{
    public const string SectionName = "Applications";

    /// <summary>Which database keeps the application history.</summary>
    public ApplicationDatabase Database { get; set; } = ApplicationDatabase.PostgreSql;

    /// <summary>
    /// PostgreSQL connection string (Npgsql), used when <see cref="Database"/> is <see cref="ApplicationDatabase.PostgreSql"/>.
    /// Without a password Npgsql takes it from <c>PGPASSWORD</c> or <c>.pgpass</c>.
    /// </summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>
    /// SQLite file, used when <see cref="Database"/> is <see cref="ApplicationDatabase.Sqlite"/>; created if missing.
    /// "~" is the home directory, a relative path is relative to the application.
    /// </summary>
    public string SqlitePath { get; set; } = "~/.cv-accelerator/applications.db";

    /// <summary>
    /// SQLite file of the former store; imported once into an empty PostgreSQL database. Empty or a missing file — no
    /// import. "~" is the home directory, a relative path is relative to the application.
    /// </summary>
    public string ImportSqlitePath { get; set; } = "";
}

public enum ApplicationDatabase
{
    PostgreSql,
    Sqlite,
}
