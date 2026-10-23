using CvAccelerator.Adaptation.Agents;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Prompts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Adaptation.Tests;

public sealed class AgentCatalogTests
{
    [Fact]
    public void TryResolve_KnownAgentAndModel()
    {
        TestData.Catalog().TryResolve("claude-code", "claude-opus-5-5", out var agent).ShouldBeTrue();

        agent!.DisplayName.ShouldBe("Claude Code");
        agent.OrcaAgentId.ShouldBe("claude");
    }

    [Theory]
    [InlineData("unknown", "claude-opus-5-5")]
    [InlineData("claude-code", "gpt-x")]
    [InlineData("Claude-Code", "claude-opus-5-5")]
    [InlineData("claude-code", "")]
    public void TryResolve_UnknownAgentOrModel_ReturnsFalse(string agentId, string modelId)
    {
        TestData.Catalog().TryResolve(agentId, modelId, out var agent).ShouldBeFalse();
        agent.ShouldBeNull();
    }

    [Fact]
    public void AddCvAdaptation_BindsRootArrayFromConfiguration()
    {
        using var provider = BuildProvider(new Dictionary<string, string?>
        {
            ["Agents:0:id"] = "claude-code",
            ["Agents:0:displayName"] = "Claude Code",
            ["Agents:0:orcaAgentId"] = "claude",
            ["Agents:0:models:0"] = "claude-opus-5-5",
            ["Agents:0:models:1"] = "claude-haiku-4-5-20251001",
            ["Agents:1:id"] = "codex",
            ["Agents:1:displayName"] = "Codex",
            ["Agents:1:orcaAgentId"] = "codex",
            ["Agents:1:models:0"] = "gpt-x",
        });

        var catalog = provider.GetRequiredService<IAgentCatalog>();

        catalog.Agents.Select(a => a.Id).ShouldBe(["claude-code", "codex"]);
        catalog.Agents[0].Models.ShouldBe(["claude-opus-5-5", "claude-haiku-4-5-20251001"]);
        catalog.TryResolve("claude-code", "claude-haiku-4-5-20251001", out _).ShouldBeTrue();
    }

    [Fact]
    public void AddCvAdaptation_RegistersStepsAndPrompts()
    {
        using var provider = BuildProvider(ValidAgent());

        provider.GetServices<IPipelineStep>().Select(s => s.Name).ShouldBe(["adapt", "copy-base-cv", "review"], ignoreOrder: true);
        provider.GetRequiredService<PromptBuilder>().ShouldNotBeNull();
        provider.GetRequiredService<PromptLibrary>().AdaptCv.DefaultVersion.ShouldBe("adapt-cv v4");
    }

    [Fact]
    public void Validation_EmptyCatalog_Fails()
    {
        using var provider = BuildProvider([]);

        var ex = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IOptions<AgentsOptions>>().Value);
        ex.Message.ShouldContain("empty");
    }

    [Fact]
    public void Validation_InvalidAgents_ReportsEveryProblem()
    {
        using var provider = BuildProvider(new Dictionary<string, string?>
        {
            ["Agents:0:id"] = "a",
            ["Agents:0:orcaAgentId"] = "claude",
            ["Agents:0:models:0"] = "m",
            ["Agents:1:id"] = "a",
            ["Agents:1:orcaAgentId"] = "claude",
            ["Agents:1:models:0"] = "m",
            ["Agents:2:id"] = "b",
            ["Agents:2:models:0"] = "m",
            ["Agents:3:id"] = "c",
            ["Agents:3:orcaAgentId"] = "claude",
            ["Agents:4:orcaAgentId"] = "claude",
            ["Agents:4:models:0"] = "m",
        });

        var ex = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IAgentCatalog>());

        ex.Failures.ShouldContain("Agents[1] 'a': duplicate Id.");
        ex.Failures.ShouldContain("Agents[2] 'b': OrcaAgentId is required.");
        ex.Failures.ShouldContain("Agents[3] 'c': at least one model is required.");
        ex.Failures.ShouldContain("Agents[4]: Id is required.");
    }

    [Fact]
    public async Task Validation_RunsOnStart()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<ILlmClient>(new FakeLlmClient(_ => "{}"));
        services.AddSingleton<IPromptStore>(new InMemoryPromptStore());
        services.AddCvAdaptation(new ConfigurationBuilder().Build());
        services.AddOptions();
        await using var provider = services.BuildServiceProvider();

        // ValidateOnStart registers a startup validator used by the host.
        var validator = provider.GetRequiredService<IStartupValidator>();
        Should.Throw<OptionsValidationException>(validator.Validate);
    }

    private static Dictionary<string, string?> ValidAgent() => new()
    {
        ["Agents:0:id"] = "claude-code",
        ["Agents:0:displayName"] = "Claude Code",
        ["Agents:0:orcaAgentId"] = "claude",
        ["Agents:0:models:0"] = "claude-sonnet-5-5",
    };

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<ILlmClient>(new FakeLlmClient(_ => "{}"));
        services.AddSingleton<IPromptStore>(new InMemoryPromptStore());
        services.AddCvAdaptation(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
