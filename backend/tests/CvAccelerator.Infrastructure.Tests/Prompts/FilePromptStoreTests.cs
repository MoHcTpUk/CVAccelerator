using CvAccelerator.Infrastructure.Prompts;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Tests.Prompts;

public sealed class FilePromptStoreTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("cvacc-prompts-");
    private readonly FilePromptStore _store;

    public FilePromptStoreTests()
    {
        _store = new FilePromptStore(Options.Create(new PromptsOptions { Directory = Path.Combine(_root.FullName, "nested") }));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public async Task Get_WithoutSavedText_ReturnsNull_AndCreatesNothing()
    {
        (await _store.GetAsync("adapt-cv", Ct)).ShouldBeNull();

        Directory.Exists(_store.DirectoryPath).ShouldBeFalse();
    }

    [Fact]
    public async Task Save_ThenGet_ReturnsText_FromAnMdFileWithoutBom()
    {
        await _store.SaveAsync("adapt-cv", "Привет, {{OUTPUT_FILE}}\n", Ct);

        (await _store.GetAsync("adapt-cv", Ct)).ShouldBe("Привет, {{OUTPUT_FILE}}\n");
        var path = Path.Combine(_store.DirectoryPath, "adapt-cv.md");
        (await File.ReadAllBytesAsync(path, Ct))[0].ShouldNotBe((byte)0xEF);
        Directory.GetFiles(_store.DirectoryPath).ShouldBe([path]);
    }

    [Fact]
    public async Task Save_ReplacesPreviousText()
    {
        await _store.SaveAsync("adapt-cv", "first", Ct);
        await _store.SaveAsync("adapt-cv", "second", Ct);

        (await _store.GetAsync("adapt-cv", Ct)).ShouldBe("second");
        Directory.GetFiles(_store.DirectoryPath).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Reset_RemovesSavedText()
    {
        await _store.SaveAsync("adapt-cv", "custom", Ct);

        (await _store.ResetAsync("adapt-cv", Ct)).ShouldBeTrue();
        (await _store.GetAsync("adapt-cv", Ct)).ShouldBeNull();
        (await _store.ResetAsync("adapt-cv", Ct)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("../adapt-cv")]
    [InlineData("Adapt-CV")]
    [InlineData("adapt cv")]
    [InlineData("-adapt")]
    public async Task InvalidId_IsRejected(string id)
    {
        await Should.ThrowAsync<ArgumentException>(() => _store.GetAsync(id, Ct));
        await Should.ThrowAsync<ArgumentException>(() => _store.SaveAsync(id, "text", Ct));
        await Should.ThrowAsync<ArgumentException>(() => _store.ResetAsync(id, Ct));
    }
}
