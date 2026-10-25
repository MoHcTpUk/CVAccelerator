using System.Net.Http.Json;
using System.Text.Json;
using CvAccelerator.Adaptation.Llm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.OpenRouter;

/// <summary>
/// OpenRouter's public model list (<c>GET models</c>, no key needed), cached for
/// <see cref="OpenRouterOptions.ModelsCacheDuration"/>. Only models usable for adaptation are kept: text output,
/// <c>response_format</c> support, and no ":batch" variants (those answer asynchronously through the Batch API).
/// When a reload fails the stale list is kept.
/// </summary>
public sealed partial class OpenRouterModelCatalog(
    IHttpClientFactory httpClientFactory,
    IOptions<OpenRouterOptions> options,
    TimeProvider timeProvider,
    ILogger<OpenRouterModelCatalog> logger)
{
    private const string BatchSuffix = ":batch";
    private const decimal TokensPerPrice = 1_000_000m;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private IReadOnlyList<LlmModelInfo>? _models;
    private long _loadedAt;

    public async Task<IReadOnlyList<LlmModelInfo>> GetModelsAsync(CancellationToken ct)
    {
        if (Fresh() is { } cached)
            return cached;

        await _loadLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Fresh() is { } loaded)
                return loaded;

            try
            {
                _models = await LoadAsync(ct).ConfigureAwait(false);
                _loadedAt = timeProvider.GetTimestamp();
                LogLoaded(_models.Count);
                return _models;
            }
            catch (OpenRouterException ex) when (_models is { } stale)
            {
                LogReloadFailed(ex);
                return stale;
            }
        }
        finally
        {
            _loadLock.Release();
        }
    }

    private IReadOnlyList<LlmModelInfo>? Fresh() =>
        _models is { } models && timeProvider.GetElapsedTime(_loadedAt) < options.Value.ModelsCacheDuration ? models : null;

    private async Task<IReadOnlyList<LlmModelInfo>> LoadAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(options.Value.CatalogTimeout);

        ModelsResponse? response;
        try
        {
            var client = httpClientFactory.CreateClient(OpenRouterOptions.HttpClientName);
            response = await client.GetFromJsonAsync<ModelsResponse>("models", Json, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new OpenRouterException("Каталог моделей OpenRouter не ответил вовремя", innerException: ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            throw new OpenRouterException($"Не удалось загрузить каталог моделей OpenRouter: {ex.Message}", innerException: ex);
        }

        return
        [
            .. (response?.Data ?? [])
                .Where(m => !string.IsNullOrWhiteSpace(m.Id)
                    && !m.Id.EndsWith(BatchSuffix, StringComparison.Ordinal)
                    && (m.Architecture?.OutputModalities?.Contains("text") ?? false)
                    && (m.SupportedParameters?.Contains("response_format") ?? false))
                .OrderBy(m => m.Id, StringComparer.Ordinal)
                .Select(m => new LlmModelInfo(
                    m.Id!,
                    m.Name,
                    m.ContextLength,
                    PerMillion(m.Pricing?.Prompt),
                    PerMillion(m.Pricing?.Completion))),
        ];
    }

    /// <summary>USD per token → per million tokens; a negative price (variable, e.g. a router) is unknown.</summary>
    private static decimal? PerMillion(decimal? perToken) =>
        perToken is { } price && price >= 0 ? decimal.Round(price * TokensPerPrice, 4) : null;

    private sealed record ModelsResponse(List<ModelEntry>? Data);

    private sealed record ModelEntry(
        string? Id,
        string? Name,
        int? ContextLength,
        ModelArchitecture? Architecture,
        ModelPricing? Pricing,
        List<string>? SupportedParameters);

    private sealed record ModelArchitecture(List<string>? OutputModalities);

    /// <summary>Prices come as strings ("0.000002"), read as numbers by <see cref="JsonSerializerDefaults.Web"/>.</summary>
    private sealed record ModelPricing(decimal? Prompt, decimal? Completion);

    [LoggerMessage(Level = LogLevel.Information, Message = "OpenRouter model catalog loaded: {Count} model(s)")]
    private partial void LogLoaded(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "OpenRouter model catalog reload failed; the previous list is kept")]
    private partial void LogReloadFailed(Exception exception);
}
