using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CvAccelerator.Core.Cv;
using Xunit;

namespace CvAccelerator.Api.Tests;

/// <summary>A job through adapt → compress → review with a fake LLM, checked through the HTTP API.</summary>
public sealed class CompressJobTests
{
    [Fact]
    public async Task Long_adapted_cv_is_compressed_and_the_job_on_review_has_its_length()
    {
        using var factory = new ApiFactory { Settings = new() { ["Adaptation:Compress:MaxChars"] = "100" } };
        factory.Llm.AdaptedCv = CvOfLength(150);
        factory.Llm.CompressedCv = CvOfLength(95);
        var client = factory.CreateClient();

        var job = await RunToReviewAsync(client, onePage: true);

        Assert.Equal(95, (int)job["cvLength"]!);
        Assert.Equal(100, (int)job["cvLengthLimit"]!);
        var compress = job["steps"]!.AsArray().Single(s => (string?)s!["name"] == "compress")!;
        Assert.Equal("Сжато: 150 → 95 / 100", (string?)compress["message"]);
        Assert.Contains("150 → 95", (string?)compress["summary"]);
        Assert.Contains("compressed-cv.json", factory.Llm.Calls);

        var review = await client.GetFromJsonAsync<JsonObject>($"/api/jobs/{job["id"]}/review");
        Assert.Equal(95, CvTextLength.Count(CvJson.Parse((string)review!["proposedCv"]!)));
    }

    [Fact]
    public async Task Job_without_page_limit_skips_compression_and_has_no_limit()
    {
        using var factory = new ApiFactory { Settings = new() { ["Adaptation:Compress:MaxChars"] = "100" } };
        factory.Llm.AdaptedCv = CvOfLength(150);
        var client = factory.CreateClient();

        var job = await RunToReviewAsync(client, onePage: false);

        Assert.Equal(150, (int)job["cvLength"]!);
        Assert.Null(job["cvLengthLimit"]);
        Assert.DoesNotContain("compressed-cv.json", factory.Llm.Calls);
        var compress = job["steps"]!.AsArray().Single(s => (string?)s!["name"] == "compress")!;
        Assert.Equal("Лимит страницы выключен: сжатие не требуется", (string?)compress["message"]);
    }

    private static async Task<JsonObject> RunToReviewAsync(HttpClient client, bool onePage)
    {
        var created = await client.PostAsJsonAsync("/api/jobs", new
        {
            vacancyText = "We need C#",
            baseCv = new { basics = new { name = "Jane" } },
            providerId = ApiFactory.ProviderId,
            modelId = ApiFactory.ModelId,
            review = true,
            achievements = "",
            onePage,
        });
        created.EnsureSuccessStatusCode();
        var id = (string)(await created.Content.ReadFromJsonAsync<JsonObject>())!["jobId"]!;

        for (var i = 0; i < 200; i++)
        {
            var job = (await client.GetFromJsonAsync<JsonObject>($"/api/jobs/{id}"))!;
            var status = (string?)job["status"];
            if (status == "AwaitingReview")
                return job;
            Assert.True(status is "Queued" or "Running", $"Job ended as {status}: {job["error"]}");
            await Task.Delay(50);
        }

        throw new TimeoutException("The job did not reach the review.");
    }

    private static CvDocument CvOfLength(int length) =>
        new() { Basics = new CvBasics { Name = "Jane", Summary = new string('x', length - 4) } };
}
