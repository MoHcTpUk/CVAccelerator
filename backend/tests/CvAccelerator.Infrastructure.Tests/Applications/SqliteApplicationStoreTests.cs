using CvAccelerator.Core.Applications;
using CvAccelerator.Infrastructure.Applications;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Tests.Applications;

public sealed class SqliteApplicationStoreTests : IDisposable
{
    private static readonly DateTimeOffset Day = new(2026, 10, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("cvacc-applications-");
    private readonly SqliteApplicationStore _store;

    public SqliteApplicationStoreTests()
    {
        _store = CreateStore();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string DatabasePath => Path.Combine(_root.FullName, "nested", "applications.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _root.Delete(recursive: true);
    }

    [Fact]
    public async Task Add_ThenGetListAndBlobs()
    {
        var application = New("job-1", "Contoso", "https://contoso.example/jobs/1", Day);

        var id = await _store.AddAsync(application, Ct);

        File.Exists(DatabasePath).ShouldBeTrue();
        var record = (await _store.GetAsync(id, Ct))!;
        record.ShouldBe(new ApplicationRecord(
            id, "job-1", "Contoso", "https://contoso.example/jobs/1", "vacancy text", "claude-code", "sonnet",
            Day.AddMinutes(-5), Day, "cv-contoso.pdf"));
        (await _store.ListAsync(Ct)).ShouldBe([record]);
        (await _store.GetPdfAsync(id, Ct)).ShouldBe(application.Pdf);
        (await _store.GetCvJsonAsync(id, Ct)).ShouldBe(application.CvJson);
        (await _store.FindByJobAsync("job-1", Ct)).ShouldBe(id);
    }

    [Fact]
    public async Task SameCompanyAndVacancy_ManyApplications_NewestFirst()
    {
        const string url = "https://contoso.example/jobs/1";
        var first = await _store.AddAsync(New("job-1", "Contoso", url, Day), Ct);
        var third = await _store.AddAsync(New("job-3", "Contoso", url, Day.AddDays(2)), Ct);
        var second = await _store.AddAsync(New("job-2", "Contoso", null, Day.AddDays(1)), Ct);

        (await _store.ListAsync(Ct)).Select(r => r.Id).ShouldBe([third, second, first]);
    }

    [Fact]
    public async Task WithoutCompanyAndUrl_StoresNulls()
    {
        var id = await _store.AddAsync(New("job-1", null, null, Day), Ct);

        var record = (await _store.GetAsync(id, Ct))!;
        record.CompanyName.ShouldBeNull();
        record.VacancyUrl.ShouldBeNull();
    }

    [Fact]
    public async Task SameJobTwice_Throws()
    {
        await _store.AddAsync(New("job-1", "Contoso", null, Day), Ct);

        var ex = await Should.ThrowAsync<DuplicateApplicationException>(() => _store.AddAsync(New("job-1", "Other", null, Day), Ct));

        ex.JobId.ShouldBe("job-1");
        (await _store.ListAsync(Ct)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Delete_RemovesOnlyThatApplication()
    {
        var kept = await _store.AddAsync(New("job-1", "Contoso", null, Day), Ct);
        var removed = await _store.AddAsync(New("job-2", "Contoso", null, Day), Ct);

        (await _store.DeleteAsync(removed, Ct)).ShouldBeTrue();
        (await _store.DeleteAsync(removed, Ct)).ShouldBeFalse();

        (await _store.GetAsync(removed, Ct)).ShouldBeNull();
        (await _store.GetPdfAsync(removed, Ct)).ShouldBeNull();
        (await _store.ListAsync(Ct)).Select(r => r.Id).ShouldBe([kept]);
    }

    [Fact]
    public async Task UpdateAnnotations_ChangesOnlyGivenFields_EmptyClears()
    {
        var id = await _store.AddAsync(New("job-1", "Contoso", null, Day), Ct);

        var updated = await _store.UpdateAnnotationsAsync(id, new ApplicationAnnotationsUpdate("Позвонить в пятницу", "green", true), Ct);
        updated.ShouldNotBeNull();
        (updated.Comment, updated.Color, updated.IsFavorite).ShouldBe(("Позвонить в пятницу", "green", true));

        updated = await _store.UpdateAnnotationsAsync(id, new ApplicationAnnotationsUpdate(Color: ""), Ct);
        (updated!.Comment, updated.Color, updated.IsFavorite).ShouldBe(("Позвонить в пятницу", (string?)null, true));

        updated = await _store.UpdateAnnotationsAsync(id, new ApplicationAnnotationsUpdate(Comment: "", IsFavorite: false), Ct);
        (updated!.Comment, updated.Color, updated.IsFavorite).ShouldBe(((string?)null, (string?)null, false));
        (await _store.GetAsync(id, Ct)).ShouldBe(updated);
    }

    [Fact]
    public async Task UpdateAnnotations_Rejected_LeavesOtherMarks()
    {
        var id = await _store.AddAsync(New("job-1", "Contoso", null, Day), Ct);
        await _store.UpdateAnnotationsAsync(id, new ApplicationAnnotationsUpdate("Позвонить", "green", true), Ct);

        var updated = await _store.UpdateAnnotationsAsync(id, new ApplicationAnnotationsUpdate(IsRejected: true), Ct);

        (updated!.Comment, updated.Color, updated.IsFavorite, updated.IsRejected).ShouldBe(("Позвонить", "green", true, true));
        updated = await _store.UpdateAnnotationsAsync(id, new ApplicationAnnotationsUpdate(IsRejected: false), Ct);
        updated!.IsRejected.ShouldBeFalse();
    }

    [Fact]
    public async Task UpdateAnnotations_Answered_LeavesOtherMarks()
    {
        var id = await _store.AddAsync(New("job-1", "Contoso", null, Day), Ct);
        await _store.UpdateAnnotationsAsync(id, new ApplicationAnnotationsUpdate("Позвонить", "green", true, true), Ct);

        var updated = await _store.UpdateAnnotationsAsync(id, new ApplicationAnnotationsUpdate(IsAnswered: true), Ct);

        (updated!.Comment, updated.Color, updated.IsFavorite, updated.IsRejected, updated.IsAnswered)
            .ShouldBe(("Позвонить", "green", true, true, true));
        updated = await _store.UpdateAnnotationsAsync(id, new ApplicationAnnotationsUpdate(IsAnswered: false), Ct);
        updated!.IsAnswered.ShouldBeFalse();
    }

    [Fact]
    public async Task UpdateAnnotations_Unknown_ReturnsNull()
    {
        (await _store.UpdateAnnotationsAsync(42, new ApplicationAnnotationsUpdate(IsFavorite: true), Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task List_FavoritesFirst_ThenNewest()
    {
        var oldFavorite = await _store.AddAsync(New("job-1", "Contoso", null, Day), Ct);
        var newest = await _store.AddAsync(New("job-2", "Contoso", null, Day.AddDays(2)), Ct);
        var middle = await _store.AddAsync(New("job-3", "Contoso", null, Day.AddDays(1)), Ct);
        await _store.UpdateAnnotationsAsync(oldFavorite, new ApplicationAnnotationsUpdate(IsFavorite: true), Ct);

        (await _store.ListAsync(Ct)).Select(r => r.Id).ShouldBe([oldFavorite, newest, middle]);
    }

    [Fact]
    public async Task Version1Database_IsMigrated_KeepingData()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        await using (var connection = new SqliteConnection($"Data Source={DatabasePath}"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE applications (
                    id INTEGER PRIMARY KEY AUTOINCREMENT, job_id TEXT NOT NULL UNIQUE, company_name TEXT NULL,
                    vacancy_url TEXT NULL, vacancy_text TEXT NOT NULL, agent_id TEXT NOT NULL, model_id TEXT NOT NULL,
                    adapted_at TEXT NOT NULL, submitted_at TEXT NOT NULL, cv_json TEXT NOT NULL, pdf BLOB NOT NULL,
                    pdf_file_name TEXT NOT NULL);
                INSERT INTO applications (job_id, company_name, vacancy_text, agent_id, model_id, adapted_at, submitted_at,
                                          cv_json, pdf, pdf_file_name)
                VALUES ('job-1', 'Contoso', 'v', 'a', 'm', '2026-10-12T10:00:00.0000000Z', '2026-10-12T10:05:00.0000000Z',
                        '{}', x'00', 'cv.pdf');
                PRAGMA user_version = 1;
                """;
            await command.ExecuteNonQueryAsync(Ct);
        }

        var record = (await _store.ListAsync(Ct)).ShouldHaveSingleItem();

        record.CompanyName.ShouldBe("Contoso");
        (record.Comment, record.Color, record.IsFavorite, record.IsRejected, record.IsAnswered)
            .ShouldBe(((string?)null, (string?)null, false, false, false));
    }

    [Fact]
    public async Task Unknown_ReturnsNull()
    {
        (await _store.GetAsync(42, Ct)).ShouldBeNull();
        (await _store.GetCvJsonAsync(42, Ct)).ShouldBeNull();
        (await _store.FindByJobAsync("nope", Ct)).ShouldBeNull();
        (await _store.ListAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Reopen_KeepsData()
    {
        var id = await _store.AddAsync(New("job-1", "Contoso", null, Day), Ct);

        var reopened = CreateStore();
        await reopened.InitializeAsync(Ct);

        (await reopened.GetAsync(id, Ct))!.CompanyName.ShouldBe("Contoso");
    }

    private SqliteApplicationStore CreateStore() =>
        new(Options.Create(new ApplicationsOptions { DatabasePath = DatabasePath }));

    private static NewApplication New(string jobId, string? company, string? url, DateTimeOffset submittedAt) => new(
        jobId,
        company,
        url,
        "vacancy text",
        "claude-code",
        "sonnet",
        submittedAt.AddMinutes(-5),
        submittedAt,
        "cv-contoso.pdf",
        """{"basics":{"name":"Jane"}}""",
        [0x25, 0x50, 0x44, 0x46]);
}
