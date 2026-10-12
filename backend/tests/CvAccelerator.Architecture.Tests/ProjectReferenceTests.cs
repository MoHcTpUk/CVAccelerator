using System.Xml.Linq;

namespace CvAccelerator.Architecture.Tests;

/// <summary>Checks the dependency rules between projects by parsing the *.csproj files.</summary>
public sealed class ProjectReferenceTests
{
    private const string Core = "CvAccelerator.Core";
    private const string Adaptation = "CvAccelerator.Adaptation";
    private const string LlmOrca = "CvAccelerator.Llm.Orca";
    private const string RenderingLatex = "CvAccelerator.Rendering.Latex";
    private const string ExportPdf = "CvAccelerator.Export.Pdf";
    private const string Infrastructure = "CvAccelerator.Infrastructure";
    private const string Api = "CvAccelerator.Api";

    private static readonly Dictionary<string, string[]> AllowedReferences = new()
    {
        [Core] = [],
        [Adaptation] = [Core],
        [RenderingLatex] = [Core],
        [ExportPdf] = [Core],
        [Infrastructure] = [Core],
        [LlmOrca] = [Core, Adaptation],
        [Api] = [Core, Adaptation, LlmOrca, RenderingLatex, ExportPdf, Infrastructure],
    };

    private static readonly string[] AllowedCorePackages =
    [
        "Microsoft.Extensions.Options",
        "Microsoft.Extensions.Options.ConfigurationExtensions",
    ];

    private static readonly Lazy<Dictionary<string, XDocument>> Projects = new(LoadProjects);

    [Fact]
    public void AllSourceProjectsAreKnown()
    {
        Projects.Value.Keys.Order().ShouldBe(AllowedReferences.Keys.Order());
    }

    [Theory]
    [InlineData(Core)]
    [InlineData(Adaptation)]
    [InlineData(LlmOrca)]
    [InlineData(RenderingLatex)]
    [InlineData(ExportPdf)]
    [InlineData(Infrastructure)]
    [InlineData(Api)]
    public void ProjectReferences_FollowDependencyRules(string project)
    {
        var references = Projects.Value[project]
            .Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToList();

        references.ShouldBeSubsetOf(AllowedReferences[project], $"{project} references: {string.Join(", ", references)}");
    }

    [Fact]
    public void Core_UsesOnlyAllowedPackages()
    {
        var packages = Projects.Value[Core]
            .Descendants("PackageReference")
            .Select(e => e.Attribute("Include")!.Value)
            .ToList();

        packages.ShouldAllBe(p => IsAllowedCorePackage(p), $"Core packages: {string.Join(", ", packages)}");
    }

    private static bool IsAllowedCorePackage(string package) =>
        AllowedCorePackages.Contains(package, StringComparer.OrdinalIgnoreCase)
        || (package.StartsWith("Microsoft.Extensions.", StringComparison.OrdinalIgnoreCase)
            && package.EndsWith(".Abstractions", StringComparison.OrdinalIgnoreCase));

    private static Dictionary<string, XDocument> LoadProjects()
    {
        var sourceDirectory = Path.Combine(FindBackendDirectory().FullName, "src");

        return Directory
            .EnumerateFiles(sourceDirectory, "*.csproj", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), path => XDocument.Load(path), StringComparer.Ordinal);
    }

    private static DirectoryInfo FindBackendDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CvAccelerator.slnx")))
                return dir;
        }

        throw new InvalidOperationException(
            $"CvAccelerator.slnx not found above {AppContext.BaseDirectory}.");
    }
}
