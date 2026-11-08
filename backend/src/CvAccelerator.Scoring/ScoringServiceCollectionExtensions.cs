using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.DependencyInjection;

namespace CvAccelerator.Scoring;

public static class ScoringServiceCollectionExtensions
{
    /// <summary>Registers the "ats-score" step; its LLM client and prompts come from <c>AddCvAdaptation</c>.</summary>
    public static IServiceCollection AddCvScoring(this IServiceCollection services) =>
        services.AddSingleton<IPipelineStep, AtsScoreStep>();
}
