using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Api.Endpoints;

namespace CvAccelerator.Api.Tests;

public sealed class PromptsEndpointsTests
{
    private static CancellationToken Ct => TestData.Ct;

    [Fact]
    public async Task List_ReturnsDefaultAdaptCvPrompt()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var prompt = (await client.GetFromJsonAsync<List<PromptDto>>("/api/prompts", TestData.Json, Ct))!.ShouldHaveSingleItem();

        prompt.Id.ShouldBe("adapt-cv");
        prompt.Title.ShouldNotBeNullOrWhiteSpace();
        prompt.IsCustomized.ShouldBeFalse();
        prompt.Version.ShouldBe("adapt-cv v4");
        prompt.Text.ShouldBe(prompt.DefaultText);
        prompt.Text.ShouldStartWith("# Task:");
        prompt.Placeholders.Select(p => p.Name).ShouldBe(["{{VACANCY_FILE}}", "{{BASE_CV_FILE}}", "{{OUTPUT_FILE}}", "{{SUMMARY_FILE}}"]);
    }

    [Fact]
    public async Task SavedText_IsUsedByNextJob_UntilReset()
    {
        var prompts = new ConcurrentQueue<string>();
        var llm = new FakeLlmClient(request =>
        {
            prompts.Enqueue(request.Prompt);
            return TestData.CvFor("Northwind Health");
        });
        await using var factory = new ApiFactory(llm);
        using var client = factory.CreateClient();

        var saved = await PutAsync(client, "adapt-cv", "Custom: read {{VACANCY_FILE}}, write {{OUTPUT_FILE}}.");

        saved.IsCustomized.ShouldBeTrue();
        saved.Version.ShouldStartWith("adapt-cv custom-");
        saved.Text.ShouldBe("Custom: read {{VACANCY_FILE}}, write {{OUTPUT_FILE}}.");
        var reloaded = (await client.GetFromJsonAsync<PromptDto>("/api/prompts/adapt-cv", TestData.Json, Ct))!;
        (reloaded.Text, reloaded.Version, reloaded.IsCustomized).ShouldBe((saved.Text, saved.Version, true));

        // The job may fail later without Tectonic: only the adaptation prompt matters here.
        await client.WaitFinishedAsync(await client.CreateJobAsync());
        prompts.TryDequeue(out var custom).ShouldBeTrue();
        custom.ShouldBe($"<!-- prompt: {saved.Version} -->\nCustom: read vacancy.txt, write adapted-cv.json.");

        var reset = await client.PostAsync("/api/prompts/adapt-cv/reset", null, Ct);
        reset.StatusCode.ShouldBe(HttpStatusCode.OK);
        var restored = (await reset.Content.ReadFromJsonAsync<PromptDto>(TestData.Json, Ct))!;
        restored.IsCustomized.ShouldBeFalse();
        restored.Text.ShouldBe(restored.DefaultText);
        restored.Version.ShouldBe("adapt-cv v4");

        await client.WaitFinishedAsync(await client.CreateJobAsync());
        prompts.TryDequeue(out var standard).ShouldBeTrue();
        standard.ShouldStartWith("<!-- prompt: adapt-cv v4 -->\n# Task:");
    }

    [Fact]
    public async Task SavingDefaultText_IsReset()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        var prompt = (await client.GetFromJsonAsync<PromptDto>("/api/prompts/adapt-cv", TestData.Json, Ct))!;
        await PutAsync(client, "adapt-cv", "custom");

        var saved = await PutAsync(client, "adapt-cv", prompt.DefaultText);

        saved.IsCustomized.ShouldBeFalse();
        saved.Version.ShouldBe("adapt-cv v4");
    }

    [Theory]
    [InlineData("""{ "text": "" }""", "text: промпт не может быть пустым")]
    [InlineData("""{ "text": "  \n " }""", "text: промпт не может быть пустым")]
    [InlineData("""{ }""", "text: промпт не может быть пустым")]
    public async Task Save_InvalidText_Returns400(string body, string detail)
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PutAsync(
            "/api/prompts/adapt-cv", new StringContent(body, System.Text.Encoding.UTF8, "application/json"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).Detail.ShouldBe(detail);
        (await client.GetFromJsonAsync<PromptDto>("/api/prompts/adapt-cv", TestData.Json, Ct))!.IsCustomized.ShouldBeFalse();
    }

    [Fact]
    public async Task Save_TooLongText_Returns400()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync(
            "/api/prompts/adapt-cv", new { text = new string('a', PromptsEndpoints.MaxTextLength + 1) }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UnknownPrompt_Returns404()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        foreach (var response in new[]
        {
            await client.GetAsync("/api/prompts/no-such-prompt", Ct),
            await client.PutAsJsonAsync("/api/prompts/no-such-prompt", new { text = "x" }, Ct),
            await client.PostAsync("/api/prompts/no-such-prompt/reset", null, Ct),
        })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await response.ReadProblemAsync()).Detail.ShouldBe(PromptsEndpoints.PromptNotFoundDetail);
        }
    }

    private static async Task<PromptDto> PutAsync(HttpClient client, string id, string text)
    {
        var response = await client.PutAsJsonAsync($"/api/prompts/{id}", new { text }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PromptDto>(TestData.Json, Ct))!;
    }
}
