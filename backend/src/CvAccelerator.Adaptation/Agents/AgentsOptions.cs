namespace CvAccelerator.Adaptation.Agents;

/// <summary>An LLM agent that Orca can launch, with the models offered to the user.</summary>
public sealed class AgentDefinition
{
    /// <summary>Catalog id used by the API and jobs, e.g. "claude-code".</summary>
    public string Id { get; set; } = "";

    public string DisplayName { get; set; } = "";

    /// <summary>Value of <c>orca orchestration worker-start --agent</c>, e.g. "claude".</summary>
    public string OrcaAgentId { get; set; } = "";

    // Must stay empty here: the configuration binder appends to initial items.
    public List<string> Models { get; set; } = [];
}

/// <summary>Agent catalog bound from the root configuration array "Agents".</summary>
public sealed class AgentsOptions
{
    public const string SectionName = "Agents";

    public List<AgentDefinition> Items { get; set; } = [];
}
