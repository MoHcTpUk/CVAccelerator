using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CvAccelerator.Adaptation;

public static class AdaptationServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="LlmProviderCatalog"/>, <see cref="ILlmClient"/> → <see cref="LlmRouter"/>,
    /// <see cref="PromptLibrary"/>, <see cref="PromptBuilder"/>, <see cref="CvRefinementService"/>,
    /// <see cref="DefaultAchievements"/> and the "adapt", "copy-base-cv" and "review" steps.
    /// Each <see cref="ILlmProvider"/> is registered by its implementation, <see cref="Core.Prompts.IPromptStore"/> by
    /// the infrastructure.
    /// </summary>
    public static IServiceCollection AddCvAdaptation(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<AchievementsOptions>(configuration.GetSection(AchievementsOptions.SectionName));
        services.TryAddSingleton<DefaultAchievements>();
        services.TryAddSingleton<LlmProviderCatalog>();
        services.TryAddSingleton<ILlmClient, LlmRouter>();
        services.TryAddSingleton<PromptLibrary>();
        services.TryAddSingleton<PromptBuilder>();
        services.TryAddSingleton<ICvRefiner, CvRefinementService>();
        services.AddSingleton<IPipelineStep, CvAdaptationStep>();
        services.AddSingleton<IPipelineStep, CopyBaseCvStep>();
        services.AddSingleton<IPipelineStep, ReviewStep>();

        return services;
    }
}
