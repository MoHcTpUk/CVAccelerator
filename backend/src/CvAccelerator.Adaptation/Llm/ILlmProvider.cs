namespace CvAccelerator.Adaptation.Llm;

/// <summary>An agent of a provider (e.g. Claude Code in Orca) with the models offered to the user.</summary>
public sealed record LlmAgentInfo(string Id, string DisplayName, IReadOnlyList<string> Models);

/// <summary>A model of a provider without agents. Prices are USD per million tokens; <c>null</c> — unknown.</summary>
public sealed record LlmModelInfo(
    string Id,
    string? Name = null,
    int? ContextLength = null,
    decimal? PromptPrice = null,
    decimal? CompletionPrice = null);

/// <summary>
/// An LLM provider: runs requests and describes what the user can choose. A provider either has agents (each with its
/// own models, e.g. Orca) or none (<see cref="Agents"/> is <c>null</c>: the model is chosen directly from
/// <see cref="GetModelsAsync"/>, e.g. OpenRouter).
/// </summary>
public interface ILlmProvider : ILlmClient
{
    /// <summary>Id used by the API, jobs and the history, e.g. "orca".</summary>
    string Id { get; }

    string DisplayName { get; }

    /// <summary>Agents with their models; <c>null</c> — the provider has no agents.</summary>
    IReadOnlyList<LlmAgentInfo>? Agents { get; }

    /// <summary>Model preselected in the UI for a provider without agents; <c>null</c> — the first one.</summary>
    string? DefaultModelId { get; }

    /// <summary>
    /// Models of a provider without agents (empty for one with agents). Throws a
    /// <see cref="Core.Pipeline.PipelineException"/> when the catalog is unavailable.
    /// </summary>
    Task<IReadOnlyList<LlmModelInfo>> GetModelsAsync(CancellationToken ct);
}
