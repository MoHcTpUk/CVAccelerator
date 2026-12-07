using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CvAccelerator.Export.Pdf;

public static class PdfExportServiceCollectionExtensions
{
    /// <summary>
    /// Registers the LaTeX compiler, PDF inspector, fit strategies, <see cref="OnePageFitter"/>, the "export-pdf" step,
    /// <see cref="TectonicHealthCheck"/> (as a service; the API registers it as a health check) and the warm-up service.
    /// Requires <see cref="Core.Processes.IProcessRunner"/> and <see cref="Core.Rendering.ILatexRenderer"/>.
    /// </summary>
    public static IServiceCollection AddPdfExport(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<TectonicOptions>(configuration.GetSection(TectonicOptions.SectionName));
        services.Configure<FitOptions>(configuration.GetSection(FitOptions.SectionName));

        services.TryAddSingleton<ILatexCompiler, TectonicCompiler>();
        services.TryAddSingleton<IPdfInspector, PdfInspector>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFitStrategy, CompactSpacingStrategy>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFitStrategy, ShrinkMarginsStrategy>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFitStrategy, ShrinkFontStrategy>());
        services.TryAddSingleton<OnePageFitter>();
        services.AddSingleton<IPipelineStep, ExportPdfStep>();
        services.TryAddSingleton<TectonicHealthCheck>();
        services.AddHostedService<TectonicWarmupService>();

        return services;
    }
}
