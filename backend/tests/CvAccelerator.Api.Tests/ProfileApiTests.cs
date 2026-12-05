using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace CvAccelerator.Api.Tests;

/// <summary>The profile keeps only the base CV: the achievements notes are gone from the API and the prompts.</summary>
public sealed class ProfileApiTests
{
    [Fact]
    public async Task Profile_has_no_achievements()
    {
        using var factory = new ApiFactory();

        var profile = await factory.CreateClient().GetFromJsonAsync<JsonObject>("/api/profile");

        Assert.True(profile!.ContainsKey("baseCv"));
        Assert.False(profile.ContainsKey("achievements"));
    }

    [Fact]
    public async Task Achievements_endpoint_is_gone()
    {
        using var factory = new ApiFactory();

        var response = await factory.CreateClient().PutAsJsonAsync("/api/profile/achievements", new { text = "notes" });

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
    }

    [Fact]
    public async Task Achievements_of_an_old_client_are_ignored()
    {
        using var factory = new ApiFactory { FakePdf = true };
        var client = factory.CreateClient();
        const string notes = "Moved report generation to Hangfire";

        var created = await client.PostAsJsonAsync("/api/jobs", new
        {
            vacancyText = "We need C#",
            baseCv = new { basics = new { name = "Jane" } },
            providerId = ApiFactory.ProviderId,
            modelId = ApiFactory.ModelId,
            onePage = false,
            achievements = notes,
        });
        created.EnsureSuccessStatusCode();
        var id = (string)(await created.Content.ReadFromJsonAsync<JsonObject>())!["jobId"]!;
        await WaitForAdaptationAsync(factory, client, id);

        var adapt = factory.Llm.Requests.Single(r => r.OutputFileName == "adapted-cv.json");
        Assert.DoesNotContain(notes, adapt.Prompt);
        Assert.DoesNotContain("achievements.md", adapt.Prompt);
        Assert.DoesNotContain(adapt.Attachments, a => a.FileName == "achievements.md" || a.Content.Contains(notes));
    }

    private static async Task WaitForAdaptationAsync(ApiFactory factory, HttpClient client, string id)
    {
        for (var i = 0; i < 200; i++)
        {
            var job = (await client.GetFromJsonAsync<JsonObject>($"/api/jobs/{id}"))!;
            var status = (string?)job["status"];
            if (factory.Llm.Calls.Contains("adapted-cv.json"))
                return;
            Assert.True(status is "Queued" or "Running", $"Job ended as {status} before adaptation: {job["error"]}");
            await Task.Delay(50);
        }

        throw new TimeoutException("The job did not reach the adaptation.");
    }
}
