using CvAccelerator.Adaptation;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Prompts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.Orca.Tests;

public sealed class ServiceRegistrationTests
{
    [Fact]
    public void AddOrcaLlmClient_RegistersClientHealthCheckAndDefaults()
    {
        using var provider = Build([]);

        provider.GetRequiredService<ILlmClient>().ShouldBeOfType<OrcaLlmClient>();
        provider.GetRequiredService<OrcaHealthCheck>().ShouldNotBeNull();
        provider.GetServices<IPipelineStep>().Select(s => s.Name).ShouldContain(CvAdaptationStep.StepName);

        var options = provider.GetRequiredService<IOptions<OrcaOptions>>().Value;
        options.ExecutablePath.ShouldBe("orca");
        options.WorkspacePath.ShouldBe("~/.cv-accelerator/orca-workspace");
        options.GetWorkspacePath().ShouldBe(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cv-accelerator", "orca-workspace"));
        options.GetWorktreeSelector().ShouldBe($"path:{options.GetWorkspacePath()}");
        options.JobsDirectory.ShouldBe("jobs");
        options.CommandTimeout.ShouldBe(TimeSpan.FromMinutes(1));
        options.WorkerStartTimeout.ShouldBe(TimeSpan.FromMinutes(3));
        options.WorkerTimeout.ShouldBe(TimeSpan.FromMinutes(15));
        options.WaitSlice.ShouldBe(TimeSpan.FromMinutes(1));
        options.IdleRecheckSlice.ShouldBe(TimeSpan.FromSeconds(10));
        options.CleanupTimeout.ShouldBe(TimeSpan.FromSeconds(30));
        options.CoordinatorTitle.ShouldBe("CV Accelerator");
        options.RemoveEnvironmentPrefixes.ShouldBe(["ORCA_"]);
        options.KeepExchangeDirectories.ShouldBeFalse();
    }

    [Fact]
    public void AddOrcaLlmClient_BindsSection_PrefixesAreNotDuplicated()
    {
        using var provider = Build(new Dictionary<string, string?>
        {
            ["Orca:ExecutablePath"] = "/Applications/Orca.app/Contents/Resources/bin/orca",
            ["Orca:WorktreeSelector"] = "name:workers",
            ["Orca:WaitSlice"] = "00:00:30",
            ["Orca:RemoveEnvironmentPrefixes:0"] = "ORCA_",
            ["Orca:RemoveEnvironmentPrefixes:1"] = "CLAUDE_",
            ["Orca:KeepExchangeDirectories"] = "true",
        });

        var options = provider.GetRequiredService<IOptions<OrcaOptions>>().Value;

        options.ExecutablePath.ShouldBe("/Applications/Orca.app/Contents/Resources/bin/orca");
        options.GetWorktreeSelector().ShouldBe("name:workers");
        options.WaitSlice.ShouldBe(TimeSpan.FromSeconds(30));
        options.RemoveEnvironmentPrefixes.ShouldBe(["ORCA_", "CLAUDE_"]);
        options.KeepExchangeDirectories.ShouldBeTrue();
    }

    [Fact]
    public void Validation_RejectsBadFormats()
    {
        using var provider = Build(new Dictionary<string, string?>
        {
            ["Orca:ExecutablePath"] = " ",
            ["Orca:JobsDirectory"] = "../outside",
            ["Orca:WorkerTimeout"] = "-00:00:01",
            ["Orca:WaitSlice"] = "00:00:00",
        });

        var ex = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        ex.Failures.ShouldContain("Orca:ExecutablePath is required.");
        ex.Failures.ShouldContain("Orca:JobsDirectory must be a relative folder name inside the workspace.");
        ex.Failures.ShouldContain("Orca:WorkerTimeout must be positive.");
        ex.Failures.ShouldContain("Orca:WaitSlice must be positive.");
    }

    [Fact]
    public void Validation_DoesNotRequireExistingWorkspace()
    {
        using var provider = Build(new Dictionary<string, string?> { ["Orca:WorkspacePath"] = "/nonexistent/cvacc-workspace" });

        Should.NotThrow(() => provider.GetRequiredService<IStartupValidator>().Validate());
    }

    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Agents:0:id"] = "claude-code",
                ["Agents:0:displayName"] = "Claude Code",
                ["Agents:0:orcaAgentId"] = "claude",
                ["Agents:0:models:0"] = "claude-sonnet-5-5",
            })
            .AddInMemoryCollection(settings)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<IProcessRunner>(new FakeOrca());
        services.AddSingleton<IPromptStore, NoPromptStore>();
        services.AddCvAdaptation(configuration);
        services.AddOrcaLlmClient(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    /// <summary>The infrastructure's part of <c>AddCvAdaptation</c>'s dependencies: always the default prompts.</summary>
    private sealed class NoPromptStore : IPromptStore
    {
        public Task<string?> GetAsync(string promptId, CancellationToken ct = default) => Task.FromResult<string?>(null);

        public Task SaveAsync(string promptId, string text, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<bool> ResetAsync(string promptId, CancellationToken ct = default) => Task.FromResult(false);
    }
}
