using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Workspaces;
using CvAccelerator.Infrastructure.Jobs;
using CvAccelerator.Infrastructure.Processes;
using CvAccelerator.Infrastructure.Workspaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CvAccelerator.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<WorkspaceOptions>(configuration.GetSection(WorkspaceOptions.SectionName));
        services.Configure<JobsOptions>(configuration.GetSection(JobsOptions.SectionName));

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IProcessRunner, CliWrapProcessRunner>();
        services.TryAddSingleton<IWorkspaceFactory, FileSystemWorkspaceFactory>();
        services.TryAddSingleton<InMemoryJobStore>();
        services.TryAddSingleton<IJobStore>(sp => sp.GetRequiredService<InMemoryJobStore>());

        services.AddHostedService<WorkspaceJanitorService>();
        services.AddHostedService<JobStoreCleanupService>();

        return services;
    }
}
