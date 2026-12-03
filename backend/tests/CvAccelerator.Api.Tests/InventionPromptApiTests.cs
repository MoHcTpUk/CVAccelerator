using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace CvAccelerator.Api.Tests;

public sealed class InventionPromptApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public InventionPromptApiTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Prompts_list_has_the_invention_prompt()
    {
        var prompts = await _factory.CreateClient().GetFromJsonAsync<JsonArray>("/api/prompts");

        Assert.Contains(prompts!, p => (string?)p!["id"] == "invention");
    }

    [Fact]
    public async Task Malformed_blocks_are_400()
    {
        var response = await _factory.CreateClient().PutAsJsonAsync(
            "/api/prompts/invention", new { text = "{{#if SKILLS}}never closed" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
