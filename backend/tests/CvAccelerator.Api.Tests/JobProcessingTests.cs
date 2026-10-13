using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Endpoints;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using UglyToad.PdfPig;

namespace CvAccelerator.Api.Tests;

public sealed class JobProcessingTests
{
    private static CancellationToken Ct => TestData.Ct;

    [Fact]
    public async Task LlmFree_ProducesOnePagePdf()
    {
        Tectonic.SkipIfMissing();
        await using var factory = new ApiFactory(settings: ApiFactory.LlmFree);
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync();
        var job = await client.WaitFinishedAsync(id);

        job.Status.ShouldBe(JobStatus.Succeeded, job.Error?.Message);
        job.Steps.Select(s => s.Name).ShouldBe(["copy-base-cv", "render-latex", "export-pdf"]);
        job.PdfUrl.ShouldBe($"/api/jobs/{id}/pdf");
        job.FileName!.ShouldMatch(@"^cv-\d{4}-\d{2}-\d{2}\.pdf$");

        var inline = await client.GetAsync(job.PdfUrl, Ct);
        inline.StatusCode.ShouldBe(HttpStatusCode.OK);
        inline.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        inline.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("inline");
        inline.Content.Headers.ContentDisposition.FileName!.Trim('"').ShouldBe(job.FileName);
        using (var pdf = PdfDocument.Open(await inline.Content.ReadAsByteArrayAsync(Ct)))
            pdf.NumberOfPages.ShouldBe(1);

        var download = await client.GetAsync(job.PdfUrl + "?download=1", Ct);
        download.StatusCode.ShouldBe(HttpStatusCode.OK);
        download.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        download.Content.Headers.ContentDisposition.FileNameStar.ShouldBe(job.FileName);

        // The job's working directory is removed after completion.
        factory.WorkspaceRoot.EnumerateFileSystemInfos().ShouldBeEmpty();
    }

    [Fact]
    public async Task FakeLlm_TargetCompanyGoesToFileName_AndStepsProgress()
    {
        Tectonic.SkipIfMissing();
        // MaxConcurrency = 1: the second job waits in the queue while the first one blocks in the LLM step,
        // so its snapshot right after creation is observable.
        var blocker = new FakeLlmClient(_ => TestData.CvFor("Northwind Health"), waitForSignal: true);
        await using var factory = new ApiFactory(blocker);
        using var client = factory.CreateClient();

        var first = await client.CreateJobAsync();
        await blocker.WaitEnteredAsync(Ct);
        var second = await client.CreateJobAsync();

        var queued = await client.GetJobAsync(second);
        queued.Status.ShouldBe(JobStatus.Queued);
        queued.CurrentStep.ShouldBeNull();
        queued.StartedAt.ShouldBeNull();
        queued.Steps.Select(s => s.Name).ShouldBe(["adapt", "render-latex", "export-pdf"]);
        queued.Steps.ShouldAllBe(s => s.Status == JobStepStatus.Pending && s.StartedAt == null && s.FinishedAt == null);
        queued.PdfUrl.ShouldBeNull();
        queued.FileName.ShouldBeNull();

        blocker.Release();
        await client.WaitFinishedAsync(first);
        var job = await client.WaitFinishedAsync(second);

        job.Status.ShouldBe(JobStatus.Succeeded, job.Error?.Message);
        job.FileName!.ShouldStartWith("cv-northwind-health-");
        job.CurrentStep.ShouldBeNull();
        job.Error.ShouldBeNull();
        job.StartedAt.ShouldNotBeNull();
        job.FinishedAt.ShouldNotBeNull();
        job.Steps.ShouldAllBe(s => s.Status == JobStepStatus.Succeeded && s.StartedAt != null && s.FinishedAt != null);
    }

    [Fact]
    public async Task FakeLlmInvalidJson_FailsAtAdapt_AndPdfIs409()
    {
        await using var factory = new ApiFactory(new FakeLlmClient(_ => "Sorry, here is your CV: {not json"));
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync();
        var job = await client.WaitFinishedAsync(id);

        job.Status.ShouldBe(JobStatus.Failed);
        job.Error.ShouldNotBeNull();
        job.Error.Step.ShouldBe("adapt");
        job.Error.Message.ShouldContain("JSON");
        job.CurrentStep.ShouldBeNull();
        job.PdfUrl.ShouldBeNull();
        job.Steps[0].Status.ShouldBe(JobStepStatus.Failed);
        job.Steps.Skip(1).ShouldAllBe(s => s.Status == JobStepStatus.Pending);

        var pdf = await client.GetAsync($"/api/jobs/{id}/pdf", Ct);
        pdf.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await pdf.ReadProblemAsync()).Detail.ShouldBe(job.Error.Message);
    }

    [Fact]
    public async Task PdfOfRunningJob_Is409()
    {
        var llm = new FakeLlmClient(_ => TestData.BaseCvJson, waitForSignal: true);
        await using var factory = new ApiFactory(llm);
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync();
        await llm.WaitEnteredAsync(Ct);

        var job = await client.GetJobAsync(id);
        job.Status.ShouldBe(JobStatus.Running);
        job.CurrentStep.ShouldBe("adapt");
        job.Steps[0].Status.ShouldBe(JobStepStatus.Running);

        var pdf = await client.GetAsync($"/api/jobs/{id}/pdf", Ct);
        pdf.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await pdf.ReadProblemAsync()).Detail.ShouldBe("Задача ещё выполняется");

        llm.Release();
        await client.WaitFinishedAsync(id);
    }

    [Fact]
    public async Task MaxConcurrencyOne_SecondJobWaits_BothFinish()
    {
        var llm = new FakeLlmClient(_ => TestData.BaseCvJson, waitForSignal: true);
        await using var factory = new ApiFactory(llm);
        using var client = factory.CreateClient();

        var first = await client.CreateJobAsync();
        await llm.WaitEnteredAsync(Ct);
        var second = await client.CreateJobAsync();

        await Task.Delay(500, Ct);
        (await client.GetJobAsync(first)).Status.ShouldBe(JobStatus.Running);
        (await client.GetJobAsync(second)).Status.ShouldBe(JobStatus.Queued);
        llm.Calls.ShouldBe(1);

        llm.Release();

        // Without Tectonic export-pdf fails; either way both jobs reach a terminal status.
        (await client.WaitFinishedAsync(first)).Status.ShouldBeOneOf(JobStatus.Succeeded, JobStatus.Failed);
        (await client.WaitFinishedAsync(second)).Status.ShouldBeOneOf(JobStatus.Succeeded, JobStatus.Failed);
        llm.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task Cancel_RunningJob_StopsPipeline_QueuedJobIsSkipped()
    {
        var llm = new FakeLlmClient(_ => TestData.BaseCvJson, waitForSignal: true);
        await using var factory = new ApiFactory(llm);
        using var client = factory.CreateClient();

        var first = await client.CreateJobAsync();
        await llm.WaitEnteredAsync(Ct);
        var second = await client.CreateJobAsync();

        (await client.PostAsync($"/api/jobs/{second}/cancel", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var queued = await client.GetJobAsync(second);
        queued.Status.ShouldBe(JobStatus.Cancelled);
        queued.FinishedAt.ShouldNotBeNull();
        queued.Steps.ShouldAllBe(s => s.Status == JobStepStatus.Pending);

        (await client.PostAsync($"/api/jobs/{first}/cancel", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var job = await client.WaitFinishedAsync(first);
        job.Status.ShouldBe(JobStatus.Cancelled);
        job.CurrentStep.ShouldBeNull();
        job.Steps[0].Status.ShouldBe(JobStepStatus.Failed);
        job.Steps[0].Message.ShouldBe(JobSnapshot.CancelledMessage);
        job.Steps.Skip(1).ShouldAllBe(s => s.Status == JobStepStatus.Pending);

        // The cancelled queued job never reaches the LLM.
        await Task.Delay(300, Ct);
        llm.Calls.ShouldBe(1);
        (await client.GetJobAsync(second)).Status.ShouldBe(JobStatus.Cancelled);

        var again = await client.PostAsync($"/api/jobs/{first}/cancel", null, Ct);
        again.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Cancel_AwaitingReview_EndsJob_FinishedJobIs409()
    {
        await using var factory = new ApiFactory(new FakeLlmClient(_ => TestData.CvFor("Northwind Health")));
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync(TestData.Body(review: true));
        var awaiting = await client.WaitForAsync(id, j => j.Status != JobStatus.Queued && j.Status != JobStatus.Running);
        awaiting.Status.ShouldBe(JobStatus.AwaitingReview, awaiting.Error?.Message);

        (await client.PostAsync($"/api/jobs/{id}/cancel", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var job = await client.GetJobAsync(id);
        job.Status.ShouldBe(JobStatus.Cancelled);
        job.ReviewUrl.ShouldBeNull();
        job.Steps.Single(s => s.Name == "review").Status.ShouldBe(JobStepStatus.Failed);

        var approve = await client.PostAsJsonAsync(
            $"/api/jobs/{id}/approve", new JsonObject { ["cv"] = TestData.CvFor("Fabrikam") }, Ct);
        approve.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Cancel_FinishedJob_Is409_UnknownJob_Is404()
    {
        await using var factory = new ApiFactory(new FakeLlmClient(_ => "{not json"));
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync();
        (await client.WaitFinishedAsync(id)).Status.ShouldBe(JobStatus.Failed);

        var finished = await client.PostAsync($"/api/jobs/{id}/cancel", null, Ct);
        finished.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await finished.ReadProblemAsync()).Detail.ShouldBe(JobsEndpoints.JobFinishedDetail);
        (await client.GetJobAsync(id)).Status.ShouldBe(JobStatus.Failed);

        (await client.PostAsync($"/api/jobs/{JobId.New()}/cancel", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task FullQueue_Returns503()
    {
        var llm = new FakeLlmClient(_ => TestData.BaseCvJson, waitForSignal: true);
        await using var factory = new ApiFactory(llm, new Dictionary<string, string?> { ["Jobs:QueueCapacity"] = "1" });
        using var client = factory.CreateClient();

        await client.CreateJobAsync();
        await llm.WaitEnteredAsync(Ct);
        await client.CreateJobAsync();

        var response = await client.PostAsJsonAsync("/api/jobs", TestData.Body(), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.ReadProblemAsync()).Detail.ShouldBe("Очередь задач переполнена");
        llm.Release();
    }

    [Fact]
    public async Task Review_PausesAfterAdapt_ApprovedEditsGoToPdf()
    {
        Tectonic.SkipIfMissing();
        await using var factory = new ApiFactory(new FakeLlmClient(_ => TestData.CvFor("Northwind Health")));
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync(TestData.Body(review: true));
        var awaiting = await client.WaitForAsync(id, j => j.Status != JobStatus.Queued && j.Status != JobStatus.Running);

        awaiting.Status.ShouldBe(JobStatus.AwaitingReview, awaiting.Error?.Message);
        awaiting.ReviewUrl.ShouldBe($"/api/jobs/{id}/review");
        awaiting.PdfUrl.ShouldBeNull();
        awaiting.CurrentStep.ShouldBe("review");
        awaiting.Steps.Select(s => (s.Name, s.Status)).ShouldBe(
        [
            ("adapt", JobStepStatus.Succeeded),
            ("review", JobStepStatus.Running),
            ("render-latex", JobStepStatus.Pending),
            ("export-pdf", JobStepStatus.Pending),
        ]);

        var review = (await client.GetFromJsonAsync<JobReviewDto>(awaiting.ReviewUrl, TestData.Json, Ct))!;
        review.BaseCv.ShouldBe(CvJson.Serialize(TestData.BaseCv));
        review.ProposedCv.ShouldBe(TestData.CvFor("Northwind Health"));

        var approve = await client.PostAsJsonAsync(
            $"/api/jobs/{id}/approve", new JsonObject { ["cv"] = TestData.CvFor("Fabrikam") }, Ct);
        approve.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        var job = await client.WaitFinishedAsync(id);
        job.Status.ShouldBe(JobStatus.Succeeded, job.Error?.Message);
        job.FileName!.ShouldStartWith("cv-fabrikam-");
        job.ReviewUrl.ShouldBeNull();
        job.Steps.ShouldAllBe(s => s.Status == JobStepStatus.Succeeded);
        job.Steps.Single(s => s.Name == "review").Message.ShouldBe(JobsEndpoints.ApprovedWithEditsMessage);

        var again = await client.PostAsJsonAsync(
            $"/api/jobs/{id}/approve", new JsonObject { ["cv"] = TestData.CvFor("Fabrikam") }, Ct);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await again.ReadProblemAsync()).Detail.ShouldBe(JobsEndpoints.NotAwaitingReviewDetail);
    }

    [Fact]
    public async Task AgentSummary_ShownOnAdaptStep()
    {
        var llm = new FakeLlmClient(_ => TestData.CvFor("Northwind Health")) { Summary = "1. **Summary rewritten** — .NET" };
        await using var factory = new ApiFactory(llm);
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync(TestData.Body(review: true));
        var job = await client.WaitForAsync(id, j => j.Status != JobStatus.Queued && j.Status != JobStatus.Running);

        job.Status.ShouldBe(JobStatus.AwaitingReview, job.Error?.Message);
        job.Steps.Select(s => s.Summary).ShouldBe(["1. **Summary rewritten** — .NET", null, null, null]);
    }

    [Fact]
    public async Task StepArtifacts_DownloadableFromEachStep()
    {
        Tectonic.SkipIfMissing();
        await using var factory = new ApiFactory(new FakeLlmClient(_ => TestData.CvFor("Northwind Health")));
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync(TestData.Body(review: true));
        var awaiting = await client.WaitForAsync(id, j => j.Status != JobStatus.Queued && j.Status != JobStatus.Running);
        awaiting.Status.ShouldBe(JobStatus.AwaitingReview, awaiting.Error?.Message);
        awaiting.Steps.Select(s => s.ArtifactUrl).ShouldBe([$"/api/jobs/{id}/steps/adapt/artifact", null, null, null]);

        await client.PostAsJsonAsync($"/api/jobs/{id}/approve", new JsonObject { ["cv"] = TestData.CvFor("Fabrikam") }, Ct);
        var job = await client.WaitFinishedAsync(id);
        job.Status.ShouldBe(JobStatus.Succeeded, job.Error?.Message);

        async Task<(HttpResponseMessage Response, JobStepDto Step)> DownloadAsync(string name)
        {
            var step = job.Steps.Single(s => s.Name == name);
            var response = await client.GetAsync(step.ArtifactUrl, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
            response.Content.Headers.ContentDisposition.FileNameStar.ShouldBe(step.ArtifactFileName);
            return (response, step);
        }

        var (adapted, adaptStep) = await DownloadAsync("adapt");
        adaptStep.ArtifactFileName!.ShouldMatch(@"^cv-northwind-health-\d{4}-\d{2}-\d{2}\.json$");
        adapted.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        (await adapted.Content.ReadAsStringAsync(Ct)).ShouldBe(TestData.CvFor("Northwind Health"));

        var (approved, reviewStep) = await DownloadAsync("review");
        reviewStep.ArtifactFileName!.ShouldStartWith("cv-fabrikam-");
        (await approved.Content.ReadAsStringAsync(Ct)).ShouldBe(TestData.CvFor("Fabrikam"));

        var (latex, latexStep) = await DownloadAsync("render-latex");
        latexStep.ArtifactFileName!.ShouldEndWith(".tex");
        (await latex.Content.ReadAsStringAsync(Ct)).ShouldContain(@"\documentclass");

        var (pdf, pdfStep) = await DownloadAsync("export-pdf");
        pdfStep.ArtifactFileName.ShouldBe(job.FileName);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        using (var document = PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync(Ct)))
            document.NumberOfPages.ShouldBe(1);
    }

    [Fact]
    public async Task StepArtifact_OfFailedOrHiddenStep_Is404()
    {
        await using var factory = new ApiFactory(new FakeLlmClient(_ => "{not json"));
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync();
        var job = await client.WaitFinishedAsync(id);
        job.Status.ShouldBe(JobStatus.Failed);
        job.Steps.ShouldAllBe(s => s.ArtifactUrl == null && s.ArtifactFileName == null);

        foreach (var step in new[] { "adapt", "review", "unknown" })
        {
            var response = await client.GetAsync($"/api/jobs/{id}/steps/{step}/artifact", Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await response.ReadProblemAsync()).Detail.ShouldBe(JobsEndpoints.StepArtifactNotFoundDetail);
        }

        (await client.GetAsync($"/api/jobs/{Guid.NewGuid():N}/steps/adapt/artifact", Ct)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Review_InvalidApprovedCv_Is400_AndJobKeepsWaiting()
    {
        await using var factory = new ApiFactory(new FakeLlmClient(_ => TestData.CvFor("Northwind Health")));
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync(TestData.Body(review: true));
        await client.WaitForAsync(id, j => j.Status == JobStatus.AwaitingReview);

        var response = await client.PostAsJsonAsync(
            $"/api/jobs/{id}/approve", new JsonObject { ["cv"] = "{\"basics\": " }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Detail!.ShouldStartWith("cv: ");
        (await client.GetJobAsync(id)).Status.ShouldBe(JobStatus.AwaitingReview);
    }

    [Fact]
    public async Task Review_NotAwaiting_Is409()
    {
        await using var factory = new ApiFactory(new FakeLlmClient(_ => "{not json"));
        using var client = factory.CreateClient();

        var id = await client.CreateJobAsync();
        var job = await client.WaitFinishedAsync(id);
        job.Steps.Select(s => s.Name).ShouldNotContain("review");

        (await client.GetAsync($"/api/jobs/{id}/review", Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var approve = await client.PostAsJsonAsync(
            $"/api/jobs/{id}/approve", new JsonObject { ["cv"] = TestData.CvFor("X") }, Ct);
        approve.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await client.PostAsJsonAsync($"/api/jobs/{JobId.New()}/approve", new JsonObject(), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
