using System.Diagnostics.CodeAnalysis;
using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Adaptation.Llm;

/// <summary>Registered providers in registration order (the UI lists them so); checks the user's choice.</summary>
public sealed class LlmProviderCatalog(IEnumerable<ILlmProvider> providers)
{
    public IReadOnlyList<ILlmProvider> Providers { get; } = [.. providers];

    public bool TryGet(string providerId, [NotNullWhen(true)] out ILlmProvider? provider)
    {
        provider = Providers.FirstOrDefault(p => string.Equals(p.Id, providerId, StringComparison.Ordinal));
        return provider is not null;
    }

    /// <summary>
    /// Checks provider, agent and model; returns the problem for the user (Russian) or <c>null</c>. A provider with
    /// agents needs an agent offering the model; one without agents takes no agent and a model from its catalog — when
    /// the catalog is unavailable any model is accepted and the provider itself rejects an unknown one.
    /// </summary>
    public async Task<string?> ValidateAsync(string providerId, string? agentId, string modelId, CancellationToken ct)
    {
        if (!TryGet(providerId, out var provider))
            return $"Неизвестный провайдер '{providerId}'";
        if (string.IsNullOrWhiteSpace(modelId))
            return "Модель не указана";

        if (provider.Agents is { } agents)
        {
            if (string.IsNullOrEmpty(agentId))
                return $"Для провайдера '{providerId}' нужно выбрать агента";
            var agent = agents.FirstOrDefault(a => string.Equals(a.Id, agentId, StringComparison.Ordinal));
            if (agent is null)
                return $"Неизвестный агент '{agentId}'";
            return agent.Models.Contains(modelId, StringComparer.Ordinal)
                ? null
                : $"Модель '{modelId}' недоступна для агента '{agentId}'";
        }

        if (!string.IsNullOrEmpty(agentId))
            return $"У провайдера '{providerId}' нет агентов: agentId не указывается";

        IReadOnlyList<LlmModelInfo> models;
        try
        {
            models = await provider.GetModelsAsync(ct).ConfigureAwait(false);
        }
        catch (PipelineException)
        {
            return null;
        }

        return models.Count == 0 || models.Any(m => string.Equals(m.Id, modelId, StringComparison.Ordinal))
            ? null
            : $"Модель '{modelId}' не найдена в каталоге {provider.DisplayName}";
    }

    /// <summary>Who does the work, for statuses: the agent's name, or the provider's for one without agents.</summary>
    public string Describe(string providerId, string? agentId)
    {
        if (!TryGet(providerId, out var provider))
            return agentId ?? providerId;
        return provider.Agents?.FirstOrDefault(a => string.Equals(a.Id, agentId, StringComparison.Ordinal))?.DisplayName
            ?? provider.DisplayName;
    }
}
