using CvAccelerator.Adaptation.Agents;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Adaptation;

public static class AdaptationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the agent catalog (root array "Agents", validated on start), <see cref="PromptLibrary"/>,
    /// <see cref="PromptBuilder"/> and the "adapt", "copy-base-cv" and "review" steps. <see cref="Llm.ILlmClient"/> is
    /// registered by its implementation, <see cref="Core.Prompts.IPromptStore"/> by the infrastructure.
    /// </summary>
    public static IServiceCollection AddCvAdaptation(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // An array at the root of a section cannot be bound to a class directly: bind it to Items.
        services.AddOptions<AgentsOptions>()
            .Configure(options => configuration.GetSection(AgentsOptions.SectionName).Bind(options.Items))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AgentsOptions>, AgentsOptionsValidator>());

        services.TryAddSingleton<IAgentCatalog, AgentCatalog>();
        services.TryAddSingleton<PromptLibrary>();
        services.TryAddSingleton<PromptBuilder>();
        services.AddSingleton<IPipelineStep, CvAdaptationStep>();
        services.AddSingleton<IPipelineStep, CopyBaseCvStep>();
        services.AddSingleton<IPipelineStep, ReviewStep>();

        return services;
    }
}
