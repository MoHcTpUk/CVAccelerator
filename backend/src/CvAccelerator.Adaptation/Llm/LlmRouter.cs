using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Adaptation.Llm;

/// <summary><see cref="ILlmClient"/> of the pipeline: hands the request to the provider named by <see cref="LlmRequest.ProviderId"/>.</summary>
public sealed class LlmRouter(LlmProviderCatalog catalog) : ILlmClient
{
    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!catalog.TryGet(request.ProviderId, out var provider))
            throw new ProviderNotFoundException(request.ProviderId);

        return provider.CompleteAsync(request, ct);
    }

    private sealed class ProviderNotFoundException(string providerId)
        : PipelineException(CvAdaptationStep.StepName, $"Провайдер '{providerId}' не подключён");
}
