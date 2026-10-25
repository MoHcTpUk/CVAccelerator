using CvAccelerator.Adaptation.Llm;

namespace CvAccelerator.Api.Contracts;

public sealed record AgentDto(string Id, string DisplayName, IReadOnlyList<string> Models);

/// <summary>
/// An LLM provider for the UI. <see cref="Agents"/> is <c>null</c> for a provider without agents: its models come from
/// <c>GET /api/providers/{id}/models</c>, <see cref="DefaultModelId"/> is preselected.
/// </summary>
public sealed record ProviderDto(string Id, string DisplayName, string? DefaultModelId, IReadOnlyList<AgentDto>? Agents)
{
    public static ProviderDto From(ILlmProvider provider) => new(
        provider.Id,
        provider.DisplayName,
        provider.DefaultModelId,
        provider.Agents?.Select(a => new AgentDto(a.Id, a.DisplayName, [.. a.Models])).ToList());
}

/// <summary>A model of a provider without agents; prices are USD per million tokens.</summary>
public sealed record ModelDto(string Id, string? Name, int? ContextLength, decimal? PromptPrice, decimal? CompletionPrice)
{
    public static ModelDto From(LlmModelInfo model) =>
        new(model.Id, model.Name, model.ContextLength, model.PromptPrice, model.CompletionPrice);
}
