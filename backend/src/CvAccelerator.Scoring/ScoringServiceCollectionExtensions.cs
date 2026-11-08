using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.DependencyInjection;

namespace CvAccelerator.Scoring;

public static class ScoringServiceCollectionExtensions
{
    /// <summary>Registers the ATS scorer used by the "review" step and by the job processor.</summary>
    public static IServiceCollection AddCvScoring(this IServiceCollection services) =>
        services.AddSingleton<ICvScorer, AtsCvScorer>();
}
