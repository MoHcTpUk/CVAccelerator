using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CvAccelerator.Rendering.Latex;

public static class LatexRenderingServiceCollectionExtensions
{
    public static IServiceCollection AddLatexRendering(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<LatexOptions>(configuration.GetSection(LatexOptions.SectionName));

        services.TryAddSingleton<CvTemplateModelBuilder>();
        services.TryAddSingleton<ILatexRenderer, ScribanLatexRenderer>();
        services.AddSingleton<IPipelineStep, RenderLatexStep>();

        return services;
    }
}
