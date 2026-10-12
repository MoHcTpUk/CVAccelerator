using CvAccelerator.Core.IO;

namespace CvAccelerator.Core.Tests.IO;

public sealed class PathResolverTests
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    [Fact]
    public void Tilde_ResolvesToHome()
    {
        PathResolver.Resolve("~").ShouldBe(Path.GetFullPath(Home));
        PathResolver.Resolve("~/.cv-accelerator/ws").ShouldBe(Path.GetFullPath(Path.Combine(Home, ".cv-accelerator", "ws")));
    }

    [Fact]
    public void Relative_ResolvesAgainstBaseDirectory()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "base");

        PathResolver.Resolve("a/../b/c", baseDir).ShouldBe(Path.GetFullPath(Path.Combine(baseDir, "b", "c")));
    }

    [Fact]
    public void Relative_DefaultsToAppBaseDirectory()
    {
        PathResolver.Resolve("x").ShouldBe(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "x")));
    }

    [Fact]
    public void Absolute_IsNormalized()
    {
        var root = Path.GetTempPath();
        var path = Path.Combine(root, "a", "..", "b");

        PathResolver.Resolve(path, "/ignored").ShouldBe(Path.Combine(Path.GetFullPath(root), "b"));
    }
}
