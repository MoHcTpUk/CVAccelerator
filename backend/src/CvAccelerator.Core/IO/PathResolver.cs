namespace CvAccelerator.Core.IO;

public static class PathResolver
{
    /// <summary>
    /// Resolves a configured path: "~" and "~/x" are relative to the user's home directory,
    /// relative paths are relative to <paramref name="baseDirectory"/> (default <see cref="AppContext.BaseDirectory"/>).
    /// The result is a normalized absolute path.
    /// </summary>
    public static string Resolve(string path, string? baseDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            path = path.Length <= 2 ? home : Path.Combine(home, path[2..]);
        }

        return Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(path, baseDirectory ?? AppContext.BaseDirectory);
    }
}
