using CvAccelerator.Adaptation.Agents;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Prompts;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Adaptation.Tests;

internal static class TestData
{
    public const string Vacancy = "Northwind Health is hiring a Senior .NET Engineer. Kafka, Terraform, GitHub Actions.";

    public static CvDocument BaseCv { get; } = new()
    {
        Basics = new CvBasics { Name = "Alex Example", Email = "alex@example.com", Summary = "Backend engineer." },
        Work = [new CvWork { Name = "Contoso", Position = "Engineer", StartDate = "2020-01", Highlights = ["Built APIs"] }],
        Skills = [new CvSkill { Name = "Backend", Keywords = ["C#", "PostgreSQL"] }],
    };

    public static AdaptationRequest Request(string agentId = "claude-code", string modelId = "claude-sonnet-5-5") =>
        new(Vacancy, BaseCv, agentId, modelId);

    public static IAgentCatalog Catalog() => new AgentCatalog(Options.Create(new AgentsOptions
    {
        Items =
        [
            new AgentDefinition
            {
                Id = "claude-code",
                DisplayName = "Claude Code",
                OrcaAgentId = "claude",
                Models = ["claude-opus-5-5", "claude-sonnet-5-5"],
            },
            new AgentDefinition { Id = "codex", DisplayName = "Codex", OrcaAgentId = "codex", Models = ["gpt-x"] },
        ],
    }));

    public static PipelineContext Context(DirectoryInfo workDir, IProgress<StepProgress>? progress = null) => new()
    {
        JobId = JobId.New(),
        Request = Request(),
        WorkDir = workDir,
        Progress = progress ?? new RecordingProgress<StepProgress>(),
    };
}

internal sealed class FakeLlmClient(Func<LlmRequest, string> answer, string? summary = null) : ILlmClient
{
    public List<LlmRequest> Requests { get; } = [];

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct)
    {
        Requests.Add(request);
        return Task.FromResult(new LlmResponse(answer(request), summary));
    }
}

/// <summary>The user's prompt texts in memory.</summary>
internal sealed class InMemoryPromptStore : IPromptStore
{
    public Dictionary<string, string> Texts { get; } = [];

    public Task<string?> GetAsync(string promptId, CancellationToken ct = default) =>
        Task.FromResult(Texts.GetValueOrDefault(promptId));

    public Task SaveAsync(string promptId, string text, CancellationToken ct = default)
    {
        Texts[promptId] = text;
        return Task.CompletedTask;
    }

    public Task<bool> ResetAsync(string promptId, CancellationToken ct = default) =>
        Task.FromResult(Texts.Remove(promptId));
}

internal sealed class RecordingProgress<T> : IProgress<T>
{
    public List<T> Values { get; } = [];

    public void Report(T value) => Values.Add(value);
}

/// <summary>A temporary job working directory, deleted on dispose.</summary>
internal sealed class TempDirectory : IDisposable
{
    public DirectoryInfo Directory { get; } = System.IO.Directory.CreateTempSubdirectory("cvacc-adapt-");

    public void Dispose() => Directory.Delete(recursive: true);
}
