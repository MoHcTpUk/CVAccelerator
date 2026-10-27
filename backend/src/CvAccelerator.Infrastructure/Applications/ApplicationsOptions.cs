namespace CvAccelerator.Infrastructure.Applications;

/// <summary>Configuration section "Applications".</summary>
public sealed class ApplicationsOptions
{
    public const string SectionName = "Applications";

    /// <summary>
    /// PostgreSQL connection string (Npgsql). Without a password Npgsql takes it from <c>PGPASSWORD</c> or
    /// <c>.pgpass</c>.
    /// </summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>
    /// SQLite file of the former store; imported once into an empty PostgreSQL database. Empty or a missing file — no
    /// import. "~" is the home directory, a relative path is relative to the application.
    /// </summary>
    public string ImportSqlitePath { get; set; } = "";
}
