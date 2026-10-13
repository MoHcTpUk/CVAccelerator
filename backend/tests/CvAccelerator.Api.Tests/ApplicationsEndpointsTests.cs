using System.Net;
using System.Net.Http.Json;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Endpoints;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;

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
}
