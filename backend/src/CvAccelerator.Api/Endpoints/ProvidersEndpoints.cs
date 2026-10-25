using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Api.Contracts;
using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Api.Endpoints;

/// <summary>LLM providers, their agents and models for the «Провайдер → Агент → Модель» choice in the UI.</summary>
public static class ProvidersEndpoints
{
    public const string ProviderNotFoundDetail = "Провайдер не найден";

    public static RouteGroupBuilder MapProvidersEndpoints(this RouteGroupBuilder api)
    {
        var providers = api.MapGroup("/providers");
        providers.MapGet("/", (LlmProviderCatalog catalog) =>
            TypedResults.Ok(catalog.Providers.Select(ProviderDto.From).ToList()));
        providers.MapGet("/{id}/models", GetModelsAsync);
        return api;
    }

    /// <summary>The catalog of a provider without agents (empty for one with agents); 502 when it is unavailable.</summary>
    private static async Task<IResult> GetModelsAsync(string id, LlmProviderCatalog catalog, CancellationToken ct)
    {
        if (!catalog.TryGet(id, out var provider))
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: ProviderNotFoundDetail);

        try
        {
            var models = await provider.GetModelsAsync(ct).ConfigureAwait(false);
            return TypedResults.Ok(models.Select(ModelDto.From).ToList());
        }
        catch (PipelineException ex)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status502BadGateway, detail: ex.Message);
        }
    }
}
