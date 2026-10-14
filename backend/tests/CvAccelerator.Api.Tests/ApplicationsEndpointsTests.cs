using System.Net;
using System.Net.Http.Json;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Endpoints;
using CvAccelerator.Core.Applications;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace CvAccelerator.Api.Tests;

public sealed class ApplicationsEndpointsTests
{
    private const string Url = "https://northwind.example/jobs/42";

    private static CancellationToken Ct => TestData.Ct;

    [Fact]
    public async Task SucceededJob_IsRecorded_WithCvPdfAndVacancy()
    {
        Tectonic.SkipIfMissing();
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();
        var jobId = await client.CreateJobAsync(TestData.Body(company: "Northwind Health", url: Url));
        var job = await client.WaitFinishedAsync(jobId);
        job.Status.ShouldBe(JobStatus.Succeeded, job.Error?.Message);

        var created = await client.PostAsJsonAsync("/api/applications", new { jobId }, Ct);

        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        var id = (await created.Content.ReadFromJsonAsync<CreateApplicationResponse>(TestData.Json, Ct))!.Id;
        created.Headers.Location!.OriginalString.ShouldBe($"/api/applications/{id}");
        (await client.GetJobAsync(jobId)).ApplicationId.ShouldBe(id);

        var list = (await client.GetFromJsonAsync<List<ApplicationDto>>("/api/applications", TestData.Json, Ct))!;
        var item = list.ShouldHaveSingleItem();
        item.Id.ShouldBe(id);
        item.JobId.ShouldBe(jobId);
        item.CompanyName.ShouldBe("Northwind Health");
        item.VacancyUrl.ShouldBe(Url);
        item.AgentId.ShouldBe(TestData.Agent);
        item.ModelId.ShouldBe(TestData.Model);
        item.AdaptedAt.ShouldBe(job.FinishedAt!.Value);
        item.SubmittedAt.ShouldBeGreaterThanOrEqualTo(item.AdaptedAt);
        item.PdfFileName.ShouldBe(job.FileName);
        item.VacancyText.ShouldBeNull();

        var single = (await client.GetFromJsonAsync<ApplicationDto>($"/api/applications/{id}", TestData.Json, Ct))!;
        single.VacancyText.ShouldBe(TestData.Vacancy);

        var pdf = await client.GetAsync(item.PdfUrl + "?download=1", Ct);
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        pdf.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        (await pdf.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(await client.GetByteArrayAsync(job.PdfUrl, Ct));

        var cv = await client.GetAsync(item.CvUrl, Ct);
        cv.StatusCode.ShouldBe(HttpStatusCode.OK);
        CvJson.Parse(await cv.Content.ReadAsStringAsync(Ct)).Basics!.Name.ShouldBe(TestData.BaseCv.Basics!.Name);
    }

    [Fact]
    public async Task SameJobTwice_Returns409_AnotherJobForSameVacancy_IsRecorded()
    {
        Tectonic.SkipIfMissing();
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();
        var first = await client.CreateJobAsync(TestData.Body(company: "Northwind Health", url: Url));
        await client.WaitFinishedAsync(first);
        var second = await client.CreateJobAsync(TestData.Body(company: "Northwind Health", url: Url));
        await client.WaitFinishedAsync(second);

        (await client.PostAsJsonAsync("/api/applications", new { jobId = first }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var again = await client.PostAsJsonAsync("/api/applications", new { jobId = first }, Ct);
        (await client.PostAsJsonAsync("/api/applications", new { jobId = second }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);

        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await again.ReadProblemAsync()).Detail.ShouldBe(ApplicationsEndpoints.AlreadySubmittedDetail);
        (await client.GetFromJsonAsync<List<ApplicationDto>>("/api/applications", TestData.Json, Ct))!.Count.ShouldBe(2);
    }

    [Fact]
    public async Task WithoutCompanyAndUrl_IsRecorded()
    {
        Tectonic.SkipIfMissing();
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();
        var jobId = await client.CreateJobAsync();
        await client.WaitFinishedAsync(jobId);

        (await client.PostAsJsonAsync("/api/applications", new { jobId }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var item = (await client.GetFromJsonAsync<List<ApplicationDto>>("/api/applications", TestData.Json, Ct))!.ShouldHaveSingleItem();
        item.CompanyName.ShouldBeNull();
        item.VacancyUrl.ShouldBeNull();
    }

    [Fact]
    public async Task UnfinishedJob_Returns409()
    {
        // The job waits in the LLM step until released.
        var llm = new FakeLlmClient(_ => TestData.BaseCvJson, waitForSignal: true);
        await using var factory = new ApiFactory(llm);
        using var client = factory.CreateClient();
        var jobId = await client.CreateJobAsync();
        await llm.WaitEnteredAsync(Ct);

        var response = await client.PostAsJsonAsync("/api/applications", new { jobId }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.ShouldBe(ApplicationsEndpoints.JobNotSucceededDetail);
        llm.Release();
    }

    [Fact]
    public async Task UnknownOrInvalidJob_Returns404Or400()
    {
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();

        var unknown = await client.PostAsJsonAsync("/api/applications", new { jobId = Guid.NewGuid().ToString("N") }, Ct);
        var invalid = await client.PostAsJsonAsync("/api/applications", new { jobId = "nope" }, Ct);

        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UnknownApplication_Returns404_DeleteRemoves()
    {
        Tectonic.SkipIfMissing();
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();

        foreach (var path in new[] { "/api/applications/42", "/api/applications/42/pdf", "/api/applications/42/cv" })
        {
            var response = await client.GetAsync(path, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
            (await response.ReadProblemAsync()).Detail.ShouldBe(ApplicationsEndpoints.ApplicationNotFoundDetail);
        }

        var jobId = await client.CreateJobAsync();
        await client.WaitFinishedAsync(jobId);
        var created = await client.PostAsJsonAsync("/api/applications", new { jobId }, Ct);
        var id = (await created.Content.ReadFromJsonAsync<CreateApplicationResponse>(TestData.Json, Ct))!.Id;

        (await client.DeleteAsync($"/api/applications/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.DeleteAsync($"/api/applications/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetFromJsonAsync<List<ApplicationDto>>("/api/applications", TestData.Json, Ct))!.ShouldBeEmpty();
    }

    [Fact]
    public async Task Patch_SetsCommentColorAndFavorite_FavoritesListedFirst()
    {
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();
        var older = await AddAsync(factory, "job-1", DateTimeOffset.UtcNow.AddDays(-1));
        var newer = await AddAsync(factory, "job-2", DateTimeOffset.UtcNow);

        var response = await client.PatchAsJsonAsync(
            $"/api/applications/{older}", new { comment = "  Ждём ответа  ", color = "green", isFavorite = true }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var dto = (await response.Content.ReadFromJsonAsync<ApplicationDto>(TestData.Json, Ct))!;
        (dto.Comment, dto.Color, dto.IsFavorite).ShouldBe(("Ждём ответа", "green", true));
        var list = (await client.GetFromJsonAsync<List<ApplicationDto>>("/api/applications", TestData.Json, Ct))!;
        list.Select(a => a.Id).ShouldBe([older, newer]);

        var cleared = await client.PatchAsJsonAsync($"/api/applications/{older}", new { color = "" }, Ct);
        dto = (await cleared.Content.ReadFromJsonAsync<ApplicationDto>(TestData.Json, Ct))!;
        (dto.Comment, dto.Color, dto.IsFavorite).ShouldBe(("Ждём ответа", (string?)null, true));
    }

    [Fact]
    public async Task Patch_MarksRejected_AndTakesTheMarkBack()
    {
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();
        var id = await AddAsync(factory, "job-1", DateTimeOffset.UtcNow);

        var rejected = await client.PatchAsJsonAsync($"/api/applications/{id}", new { isRejected = true }, Ct);

        rejected.StatusCode.ShouldBe(HttpStatusCode.OK, await rejected.Content.ReadAsStringAsync(Ct));
        (await rejected.Content.ReadFromJsonAsync<ApplicationDto>(TestData.Json, Ct))!.IsRejected.ShouldBeTrue();
        (await client.GetFromJsonAsync<List<ApplicationDto>>("/api/applications", TestData.Json, Ct))!
            .ShouldHaveSingleItem().IsRejected.ShouldBeTrue();

        var restored = await client.PatchAsJsonAsync($"/api/applications/{id}", new { isRejected = false }, Ct);
        (await restored.Content.ReadFromJsonAsync<ApplicationDto>(TestData.Json, Ct))!.IsRejected.ShouldBeFalse();
    }

    [Fact]
    public async Task Patch_MarksAnswered_AndTakesTheMarkBack()
    {
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();
        var id = await AddAsync(factory, "job-1", DateTimeOffset.UtcNow);

        var answered = await client.PatchAsJsonAsync($"/api/applications/{id}", new { isAnswered = true }, Ct);

        answered.StatusCode.ShouldBe(HttpStatusCode.OK, await answered.Content.ReadAsStringAsync(Ct));
        (await answered.Content.ReadFromJsonAsync<ApplicationDto>(TestData.Json, Ct))!.IsAnswered.ShouldBeTrue();
        (await client.GetFromJsonAsync<List<ApplicationDto>>("/api/applications", TestData.Json, Ct))!
            .ShouldHaveSingleItem().IsAnswered.ShouldBeTrue();

        var restored = await client.PatchAsJsonAsync($"/api/applications/{id}", new { isAnswered = false }, Ct);
        (await restored.Content.ReadFromJsonAsync<ApplicationDto>(TestData.Json, Ct))!.IsAnswered.ShouldBeFalse();
    }

    [Fact]
    public async Task Patch_InvalidColorOrLongComment_Returns400_Unknown404()
    {
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();
        var id = await AddAsync(factory, "job-1", DateTimeOffset.UtcNow);

        var color = await client.PatchAsJsonAsync($"/api/applications/{id}", new { color = "pink" }, Ct);
        var comment = await client.PatchAsJsonAsync(
            $"/api/applications/{id}", new { comment = new string('x', ApplicationsEndpoints.MaxCommentLength + 1) }, Ct);
        var unknown = await client.PatchAsJsonAsync("/api/applications/42", new { isFavorite = true }, Ct);

        color.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        comment.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static Task<long> AddAsync(ApiFactory factory, string jobId, DateTimeOffset submittedAt) =>
        factory.Services.GetRequiredService<IApplicationStore>().AddAsync(
            new NewApplication(jobId, "Contoso", null, "Vacancy", TestData.Agent, TestData.Model,
                submittedAt, submittedAt, "cv.pdf", "{}", [1]),
            Ct);
}
