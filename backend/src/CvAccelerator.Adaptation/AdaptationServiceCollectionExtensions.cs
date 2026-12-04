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
    /// <see cref="PromptLibrary"/>, <see cref="PromptBuilder"/>, <see cref="JobKeywordExtractor"/>, <see cref="CvCompressor"/>, <see cref="CvRefinementService"/>
    /// and the "extract-keywords", "adapt", "copy-base-cv", "compress" and "review" steps. Each <see cref="ILlmProvider"/> is registered by its implementation,
    /// <see cref="Core.UserTexts.IUserTextStore"/> by the infrastructure.
    /// </summary>
    public static IServiceCollection AddCvAdaptation(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton<LlmProviderCatalog>();
        services.TryAddSingleton<ILlmClient, LlmRouter>();
        services.TryAddSingleton<PromptLibrary>();
        services.TryAddSingleton<PromptBuilder>();
        services.TryAddSingleton<JobKeywordExtractor>();
        services.TryAddSingleton<CvCompressor>();
        services.TryAddSingleton<ICvRefiner, CvRefinementService>();
        services.AddSingleton<IPipelineStep, ExtractKeywordsStep>();
        services.AddSingleton<IPipelineStep, CvAdaptationStep>();
        services.AddSingleton<IPipelineStep, CopyBaseCvStep>();
        services.AddSingleton<IPipelineStep, CompressStep>();
        services.AddSingleton<IPipelineStep, ReviewStep>();

        return services;
    }
}
