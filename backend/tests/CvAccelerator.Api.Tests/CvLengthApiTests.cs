using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CvAccelerator.Core.Cv;
using Microsoft.Extensions.Options;
using Xunit;

namespace CvAccelerator.Api.Tests;

public sealed class CvLengthApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public CvLengthApiTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Length_of_a_cv_object()
    {
        var cv = new CvDocument { Basics = new CvBasics { Name = "Jane", Summary = "Developer" }, Meta = new CvMeta { TargetCompany = "Acme" } };

        var response = await _factory.CreateClient().PostAsJsonAsync("/api/cv/length", new { cv });

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(CvTextLength.Count(cv), (int)body!["length"]!);
        Assert.Equal(13, (int)body["length"]!);
    }

    [Fact]
    public async Task Length_of_a_cv_string()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/cv/length", new { cv = """{"basics":{"name":"Jane"}}""" });

        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(4, (int)body!["length"]!);
    }

    [Theory]
    [InlineData("""{"cv":"{ not json"}""")]
    [InlineData("""{"cv":[1,2]}""")]
    [InlineData("""{}""")]
    [InlineData("""{"cv":""")]
    public async Task Invalid_cv_is_400(string json)
    {
        var response = await _factory.CreateClient().PostAsync(
            "/api/cv/length", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Prompts_list_has_the_compress_prompt()
    {
        var prompts = await _factory.CreateClient().GetFromJsonAsync<JsonArray>("/api/prompts");

        Assert.Contains(prompts!, p => (string?)p!["id"] == "compress-cv");
    }

    [Fact]
    public void App_starts_with_the_default_limit()
    {
        _ = _factory.CreateClient();

        var options = _factory.Services.GetService(typeof(IOptions<CompressOptions>)) as IOptions<CompressOptions>;
        Assert.Equal(4000, options!.Value.MaxChars);
        Assert.Equal(2, options.Value.MaxAttempts);
    }

    [Fact]
    public void App_does_not_start_with_a_zero_limit()
    {
        using var factory = new ApiFactory { Settings = new() { ["Adaptation:Compress:MaxChars"] = "0" } };

        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("MaxChars", error.Message);
    }
}
