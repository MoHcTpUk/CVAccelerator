using CvAccelerator.Adaptation.Llm;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.Orca;

public static class OrcaServiceCollectionExtensions
{
    public const string EnabledKey = OrcaOptions.SectionName + ":Enabled";

    /// <summary>
    /// "Orca:Enabled" (default <c>true</c>). Off where Orca cannot run, e.g. in Docker: then the API registers neither
    /// the provider nor its health check, and OpenRouter is the only provider.
    /// </summary>
    public static bool IsOrcaEnabled(this IConfiguration configuration) =>
        configuration.GetValue(EnabledKey, defaultValue: true);

    /// <summary>
    /// Registers <see cref="OrcaOptions"/> (section "Orca" with the agent catalog, validated on start),
    /// <see cref="OrcaCli"/>, the provider <see cref="ILlmProvider"/> → <see cref="OrcaLlmClient"/> and
    /// <see cref="OrcaHealthCheck"/> as a service (the API adds it to health checks). Requires
    /// <see cref="Core.Processes.IProcessRunner"/>.
    /// </summary>
    public static IServiceCollection AddOrcaLlmClient(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<OrcaOptions>()
            .Bind(configuration.GetSection(OrcaOptions.SectionName))
            .PostConfigure(options =>
            {
                if (options.RemoveEnvironmentPrefixes.Count == 0)
                    options.RemoveEnvironmentPrefixes.AddRange(OrcaOptions.DefaultRemoveEnvironmentPrefixes);
            })
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OrcaOptions>, OrcaOptionsValidator>());

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<OrcaCli>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ILlmProvider, OrcaLlmClient>());
        services.TryAddSingleton<OrcaHealthCheck>();

        return services;
    }
}
