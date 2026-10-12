using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Adaptation.Agents;

public interface IAgentCatalog
{
    IReadOnlyList<AgentDefinition> Agents { get; }

    /// <summary>Finds the agent by id; succeeds only if the agent offers <paramref name="modelId"/>.</summary>
    bool TryResolve(string agentId, string modelId, [NotNullWhen(true)] out AgentDefinition? agent);
}

public sealed class AgentCatalog(IOptions<AgentsOptions> options) : IAgentCatalog
{
    public IReadOnlyList<AgentDefinition> Agents { get; } = options.Value.Items;

    public bool TryResolve(string agentId, string modelId, [NotNullWhen(true)] out AgentDefinition? agent)
    {
        agent = Agents.FirstOrDefault(a =>
            string.Equals(a.Id, agentId, StringComparison.Ordinal)
            && a.Models.Contains(modelId, StringComparer.Ordinal));
        return agent is not null;
    }
}

/// <summary>Startup validation of the "Agents" configuration.</summary>
public sealed class AgentsOptionsValidator : IValidateOptions<AgentsOptions>
{
    public ValidateOptionsResult Validate(string? name, AgentsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Items.Count == 0)
            return ValidateOptionsResult.Fail("Agents: the agent catalog is empty.");

        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < options.Items.Count; i++)
        {
            var agent = options.Items[i];
            var label = string.IsNullOrWhiteSpace(agent.Id) ? $"Agents[{i}]" : $"Agents[{i}] '{agent.Id}'";

            if (string.IsNullOrWhiteSpace(agent.Id))
                errors.Add($"{label}: Id is required.");
            else if (!ids.Add(agent.Id))
                errors.Add($"{label}: duplicate Id.");

            if (string.IsNullOrWhiteSpace(agent.OrcaAgentId))
                errors.Add($"{label}: OrcaAgentId is required.");

            if (agent.Models.Count == 0)
                errors.Add($"{label}: at least one model is required.");
            else if (agent.Models.Any(string.IsNullOrWhiteSpace))
                errors.Add($"{label}: model ids must not be empty.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
