using CvAccelerator.Core.Jobs;
using CvAccelerator.Infrastructure.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace CvAccelerator.Infrastructure.Tests.Workspaces;

public sealed class FileSystemWorkspaceFactoryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("cva-ws-");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_root.FullName))
            _root.Delete(recursive: true);
    }

    [Fact]
    public async Task Create_MakesJobDirectoryUnderRoot()
    {
        var factory = CreateFactory();
        var jobId = JobId.New();

        await using var workspace = await factory.CreateAsync(jobId, Ct);

        workspace.Directory.Exists.ShouldBeTrue();
        workspace.Directory.FullName.ShouldBe(Path.Combine(_root.FullName, jobId.Value.ToString("N")));
    }

    [Fact]
    public async Task Dispose_DeletesDirectoryRecursively()
    {
        var workspace = await CreateFactory().CreateAsync(JobId.New(), Ct);
        var nested = Directory.CreateDirectory(Path.Combine(workspace.Directory.FullName, "sub"));
        await File.WriteAllTextAsync(Path.Combine(nested.FullName, "cv.tex"), "x", Ct);

        await workspace.DisposeAsync();
        await workspace.DisposeAsync();

        Directory.Exists(workspace.Directory.FullName).ShouldBeFalse();
    }

    [Fact]
    public async Task Dispose_KeepWorkDirs_KeepsDirectory()
    {
        var workspace = await CreateFactory(keep: true).CreateAsync(JobId.New(), Ct);

        await workspace.DisposeAsync();

        Directory.Exists(workspace.Directory.FullName).ShouldBeTrue();
    }

    [Fact]
    public void EmptyRoot_DefaultsToTempDirectory()
    {
        var factory = new FileSystemWorkspaceFactory(
            Options.Create(new WorkspaceOptions { Root = "" }), NullLogger<FileSystemWorkspaceFactory>.Instance);

        factory.RootDirectory.ShouldBe(Path.Combine(Path.GetTempPath(), "cv-accelerator", "jobs"));
    }

    [Fact]
    public void Janitor_DeletesOnlyOldDirectories()
    {
        var now = new DateTimeOffset(2026, 10, 12, 12, 0, 0, TimeSpan.Zero);
        var old = _root.CreateSubdirectory("old");
        File.WriteAllText(Path.Combine(old.FullName, "file.txt"), "x");
        Directory.SetLastWriteTimeUtc(old.FullName, now.UtcDateTime.AddHours(-25));
        var fresh = _root.CreateSubdirectory("fresh");
        Directory.SetLastWriteTimeUtc(fresh.FullName, now.UtcDateTime.AddHours(-23));

        var janitor = new WorkspaceJanitorService(
            Options.Create(new WorkspaceOptions { Root = _root.FullName, OrphanMaxAge = TimeSpan.FromHours(24) }),
            new FakeTimeProvider(now),
            NullLogger<WorkspaceJanitorService>.Instance);

        janitor.DeleteOrphans().ShouldBe(1);

        Directory.Exists(old.FullName).ShouldBeFalse();
        Directory.Exists(fresh.FullName).ShouldBeTrue();
    }

    [Fact]
    public void Janitor_MissingRoot_DoesNothing()
    {
        var janitor = new WorkspaceJanitorService(
            Options.Create(new WorkspaceOptions { Root = Path.Combine(_root.FullName, "missing") }),
            new FakeTimeProvider(),
            NullLogger<WorkspaceJanitorService>.Instance);

        janitor.DeleteOrphans().ShouldBe(0);
    }

    private FileSystemWorkspaceFactory CreateFactory(bool keep = false) =>
        new(
            Options.Create(new WorkspaceOptions { Root = _root.FullName, KeepWorkDirs = keep }),
            NullLogger<FileSystemWorkspaceFactory>.Instance);
}
