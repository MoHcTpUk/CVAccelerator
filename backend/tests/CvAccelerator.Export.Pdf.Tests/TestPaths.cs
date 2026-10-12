namespace CvAccelerator.Export.Pdf.Tests;

internal static class TestPaths
{
    private static readonly Lazy<DirectoryInfo> Root = new(FindRepositoryRoot);

    /// <summary>Repository root: the directory with .git, or the parent of the directory with CvAccelerator.slnx.</summary>
    public static DirectoryInfo RepositoryRoot => Root.Value;

    /// <summary>TestResults/export-pdf in the repository root: PDFs for manual review.</summary>
    public static DirectoryInfo ResultsDirectory =>
        Directory.CreateDirectory(Path.Combine(RepositoryRoot.FullName, "TestResults", "export-pdf"));

    public static string OutputFile(params string[] parts) => Path.Combine([AppContext.BaseDirectory, .. parts]);

    private static DirectoryInfo FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git")))
                return dir;

            if (File.Exists(Path.Combine(dir.FullName, "CvAccelerator.slnx")))
                return dir.Parent ?? dir;
        }

        throw new InvalidOperationException($"Repository root not found above {AppContext.BaseDirectory}.");
    }
}
