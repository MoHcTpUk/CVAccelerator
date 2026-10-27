namespace CvAccelerator.Api.Configuration;

/// <summary>
/// Copies <c>KEY=VALUE</c> lines of the nearest <c>.env</c> file (searched from the current directory upwards) into
/// environment variables, so an IDE run (Rider) sees the same settings as <c>docker compose</c>. Variables that are
/// already set are not overridden.
/// </summary>
/// <remarks>
/// The PostgreSQL settings of <c>.env</c> (<c>POSTGRES_*</c>) reach Npgsql as its standard <c>PG*</c> variables: the
/// application connection string leaves host, port, database, login and password to them.
/// </remarks>
internal static class DotEnvLoader
{
    /// <summary>Npgsql variable, the <c>.env</c> variable it takes the value from, and the value if neither is set.</summary>
    private static readonly (string Npgsql, string Env, string? Default)[] PostgresVariables =
    [
        ("PGHOST", "POSTGRES_HOST", "localhost"),
        ("PGPORT", "POSTGRES_PORT", "5433"),
        ("PGDATABASE", "POSTGRES_DB", "cv_accelerator"),
        ("PGUSER", "POSTGRES_USER", "cv_accelerator"),
        ("PGPASSWORD", "POSTGRES_PASSWORD", null),
    ];

    public static void Load(string fileName = ".env")
    {
        var path = FindUpwards(Directory.GetCurrentDirectory(), fileName) ?? FindUpwards(AppContext.BaseDirectory, fileName);
        if (path is not null)
            LoadFile(path);

        foreach (var (npgsql, env, defaultValue) in PostgresVariables)
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(npgsql)))
                continue;

            var value = Environment.GetEnvironmentVariable(env);
            if (string.IsNullOrEmpty(value))
                value = defaultValue;
            if (!string.IsNullOrEmpty(value))
                Environment.SetEnvironmentVariable(npgsql, value);
        }
    }

    private static void LoadFile(string path)
    {
        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            var separator = line.IndexOf('=');
            if (separator <= 0)
                continue;

            var key = line[..separator].Trim();
            var value = Unquote(line[(separator + 1)..].Trim());
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                Environment.SetEnvironmentVariable(key, value);
        }
    }

    private static string? FindUpwards(string directory, string fileName)
    {
        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
        {
            var candidate = Path.Combine(current.FullName, fileName);
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0]
            ? value[1..^1]
            : value;
}
