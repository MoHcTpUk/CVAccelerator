using CvAccelerator.Adaptation.Agents;
using CvAccelerator.Api.Contracts;

namespace CvAccelerator.Api.Endpoints;

public static class AgentsEndpoints
{
    public static RouteGroupBuilder MapAgentsEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/agents", (IAgentCatalog catalog) => TypedResults.Ok(catalog.Agents.Select(AgentDto.From).ToList()));
        return api;
    }
}
