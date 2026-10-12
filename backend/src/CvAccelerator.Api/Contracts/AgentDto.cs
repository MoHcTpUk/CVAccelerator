using CvAccelerator.Adaptation.Agents;

namespace CvAccelerator.Api.Contracts;

/// <summary>Catalog entry for the UI. <c>OrcaAgentId</c> is internal and not exposed.</summary>
public sealed record AgentDto(string Id, string DisplayName, IReadOnlyList<string> Models)
{
    public static AgentDto From(AgentDefinition agent) => new(agent.Id, agent.DisplayName, [.. agent.Models]);
}
