using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.OpenRouter;

/// <summary>Healthy when the API key is set and OpenRouter accepts it (<c>GET key</c>, free; reports the remaining limit).</summary>
public sealed class OpenRouterHealthCheck(IHttpClientFactory httpClientFactory, IOptions<OpenRouterOptions> options) : IHealthCheck
{
    public const string NoApiKey = "не задан API-ключ: задайте OPENROUTER_API_KEY (или OpenRouter__ApiKey) и перезапустите сервис";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ApiKey))
            return HealthCheckResult.Unhealthy(NoApiKey);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(o.CatalogTimeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "key");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.ApiKey);
            var client = httpClientFactory.CreateClient(OpenRouterOptions.HttpClientName);
            using var response = await client.SendAsync(request, cts.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
                return HealthCheckResult.Unhealthy("API-ключ недействителен (401): проверьте OPENROUTER_API_KEY");
            if (!response.IsSuccessStatusCode)
            {
                return HealthCheckResult.Unhealthy(
                    $"ответ {(int)response.StatusCode}: {OpenRouterLlmClient.TryParseError(body) ?? response.ReasonPhrase}");
            }

            var data = JsonNode.Parse(body)?["data"];
            var label = data?["label"]?.GetValue<string>() ?? "";
            var remaining = data?["limit_remaining"] is JsonValue value && value.TryGetValue<decimal>(out var amount)
                ? $"остаток лимита ключа ${amount.ToString("0.##", CultureInfo.InvariantCulture)}"
                : "без лимита на ключе";
            return HealthCheckResult.Healthy(
                $"OpenRouter, ключ «{label}», {remaining}",
                new Dictionary<string, object> { ["label"] = label });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("OpenRouter не ответил вовремя");
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException)
        {
            return HealthCheckResult.Unhealthy($"OpenRouter недоступен: {ex.Message}", ex);
        }
    }
}
