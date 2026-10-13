using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using Microsoft.AspNetCore.Mvc;

namespace CvAccelerator.Api.Tests;

internal static class TestData
{
    public const string Vacancy = "Northwind Health is hiring a Senior .NET Engineer. Kafka, Terraform, GitHub Actions.";
    public const string Agent = "claude-code";
    public const string Model = "claude-sonnet-5-5";

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static string BaseCvJson { get; } = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", "base-cv.json"));

    public static CvDocument BaseCv => CvJson.Parse(BaseCvJson);

    public static string CvFor(string targetCompany) =>
        CvJson.Serialize(BaseCv with { Meta = new CvMeta { TargetCompany = targetCompany } });

    public static JsonObject Body(
        object? baseCv = null,
        string vacancy = Vacancy,
        string agent = Agent,
        string model = Model,
        bool? review = null,
        string? company = null,
        string? url = null)
    {
        var body = new JsonObject
        {
            ["vacancyText"] = vacancy,
            ["baseCv"] = baseCv is null ? JsonNode.Parse(BaseCvJson) : JsonValue.Create(baseCv),
            ["agentId"] = agent,
            ["modelId"] = model,
        };
        if (review is not null)
            body["review"] = review;
        if (company is not null)
            body["companyName"] = company;
        if (url is not null)
            body["vacancyUrl"] = url;
        return body;
    }

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<string> CreateJobAsync(this HttpClient client, JsonObject? body = null)
    {
        var response = await client.PostAsJsonAsync("/api/jobs", body ?? Body(), Ct);
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync(Ct));
        var created = await response.Content.ReadFromJsonAsync<CreateJobResponse>(Json, Ct);
        response.Headers.Location!.OriginalString.ShouldBe($"/api/jobs/{created!.JobId}");
        return created.JobId;
    }

    public static async Task<JobDto> GetJobAsync(this HttpClient client, string id) =>
        (await client.GetFromJsonAsync<JobDto>($"/api/jobs/{id}", Json, Ct))!;

    /// <summary>Polls until the job reaches a terminal status (60 s timeout).</summary>
    public static async Task<JobDto> WaitFinishedAsync(this HttpClient client, string id) =>
        await client.WaitForAsync(id, j => j.Status is JobStatus.Succeeded or JobStatus.Failed or JobStatus.Cancelled);

    public static async Task<JobDto> WaitForAsync(this HttpClient client, string id, Func<JobDto, bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (true)
        {
            var job = await client.GetJobAsync(id);
            if (condition(job))
                return job;

            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"Job {id} did not reach the expected state; last status {job.Status}.");

            await Task.Delay(50, Ct);
        }
    }

    public static async Task<ProblemDetails> ReadProblemAsync(this HttpResponseMessage response)
    {
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        return (await response.Content.ReadFromJsonAsync<ProblemDetails>(Json, Ct))!;
    }
}
