using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CvAccelerator.Core;

public static class CoreServiceCollectionExtensions
{
    public static IServiceCollection AddCvCore(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<PipelineOptions>(configuration.GetSection(PipelineOptions.SectionName));
        services.PostConfigure<PipelineOptions>(options =>
        {
            if (options.RequiredArtifacts.Count == 0)
                options.RequiredArtifacts.AddRange(PipelineOptions.DefaultRequiredArtifacts);
        });

        services.AddOptions<CompressOptions>()
            .Bind(configuration.GetSection(CompressOptions.SectionName))
            .Validate(o => o.MaxChars > 0, "Adaptation:Compress:MaxChars must be positive.")
            .Validate(o => o.MaxAttempts >= 1, "Adaptation:Compress:MaxAttempts must be at least 1.")
            .ValidateOnStart();

        services.TryAddSingleton<IPipelineRunner, PipelineRunner>();
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }
}
