using CvAccelerator.Adaptation.Llm;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.OpenRouter;

public static class OpenRouterServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="OpenRouterOptions"/> (section "OpenRouter", formats validated on start; the key falls back to
    /// OPENROUTER_API_KEY), the "openrouter" HTTP client, <see cref="OpenRouterModelCatalog"/>, the provider
    /// <see cref="ILlmProvider"/> → <see cref="OpenRouterLlmClient"/> and <see cref="OpenRouterHealthCheck"/> as a
    /// service (the API adds it to health checks).
    /// </summary>
    public static IServiceCollection AddOpenRouterLlmClient(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<OpenRouterOptions>()
            .Bind(configuration.GetSection(OpenRouterOptions.SectionName))
            .PostConfigure(options =>
            {
                if (string.IsNullOrWhiteSpace(options.ApiKey))
                    options.ApiKey = Environment.GetEnvironmentVariable(OpenRouterOptions.ApiKeyEnvironmentVariable) ?? "";
                options.ApiKey = options.ApiKey.Trim();
                if (!options.BaseUrl.EndsWith('/'))
                    options.BaseUrl += "/";
            })
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpenRouterOptions>, OpenRouterOptionsValidator>());

        // No client timeout: completions and catalog requests have their own deadlines.
        services.AddHttpClient(OpenRouterOptions.HttpClientName).ConfigureHttpClient((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<OpenRouterOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl);
            client.Timeout = Timeout.InfiniteTimeSpan;
            if (!string.IsNullOrWhiteSpace(options.AppTitle))
                client.DefaultRequestHeaders.Add("X-OpenRouter-Title", options.AppTitle);
        });

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<OpenRouterModelCatalog>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ILlmProvider, OpenRouterLlmClient>());
        services.TryAddSingleton<OpenRouterHealthCheck>();

        return services;
    }
}
