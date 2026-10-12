using System.Net;
using System.Text.Json;
using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Api.Tests;

public sealed class AgentsAndRoutingTests
{
    private static CancellationToken Ct => TestData.Ct;

    [Fact]
    public async Task Agents_ReturnsCatalogWithoutOrcaAgentId()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/agents", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadAsStringAsync(Ct);
        json.ShouldNotContain("orcaAgentId", Case.Insensitive);

        using var document = JsonDocument.Parse(json);
        var agent = document.RootElement.EnumerateArray().ShouldHaveSingleItem();
        agent.GetProperty("id").GetString().ShouldBe("claude-code");
        agent.GetProperty("displayName").GetString().ShouldBe("Claude Code");
        agent.GetProperty("models").EnumerateArray().Select(m => m.GetString())
            .ShouldBe(["claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-4-5-20251001"]);
    }

    [Fact]
    public async Task UnknownApiRoute_Returns404ProblemDetails()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/unknown", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.ReadProblemAsync();
        problem.Status.ShouldBe(404);
    }

    [Fact]
    public async Task UnknownPipelineStep_PreventsStartup()
    {
        await using var factory = new ApiFactory(settings: new Dictionary<string, string?> { ["Pipeline:Steps:0"] = "no-such-step" });

        var exception = Should.Throw<Exception>(() => factory.CreateClient());

        Flatten(exception).OfType<PipelineConfigurationException>().ShouldHaveSingleItem()
            .Message.ShouldContain("no-such-step");
    }

    [Fact]
    public async Task Health_ReportsChecksInExpectedFormat()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var healthy = await client.GetAsync("/health", Ct);
        healthy.StatusCode.ShouldBe(HttpStatusCode.OK);
        using (var document = JsonDocument.Parse(await healthy.Content.ReadAsStringAsync(Ct)))
        {
            var root = document.RootElement;
            root.GetProperty("status").GetString().ShouldBe("Healthy");
            var checks = root.GetProperty("checks").EnumerateArray().ToList();
            checks.Select(c => c.GetProperty("name").GetString()).ShouldBe(["orca", "tectonic"]);
            foreach (var check in checks)
            {
                check.GetProperty("status").GetString().ShouldBe("Healthy");
                check.GetProperty("description").GetString().ShouldNotBeNullOrEmpty();
                check.GetProperty("durationMs").ValueKind.ShouldBe(JsonValueKind.Number);
            }
        }

        factory.OrcaHealth = Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy("Orca не запущена");
        var unhealthy = await client.GetAsync("/health", Ct);
        unhealthy.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        using (var document = JsonDocument.Parse(await unhealthy.Content.ReadAsStringAsync(Ct)))
        {
            document.RootElement.GetProperty("status").GetString().ShouldBe("Unhealthy");
            var orca = document.RootElement.GetProperty("checks").EnumerateArray().First();
            orca.GetProperty("status").GetString().ShouldBe("Unhealthy");
            orca.GetProperty("description").GetString().ShouldBe("Orca не запущена");
        }
    }

    private static IEnumerable<Exception> Flatten(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            yield return e;
            if (e is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Flatten))
                    yield return inner;
            }
        }
    }
}
