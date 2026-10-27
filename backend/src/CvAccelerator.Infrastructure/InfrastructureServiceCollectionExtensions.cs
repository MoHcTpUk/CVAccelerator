using CvAccelerator.Core.Applications;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Prompts;
using CvAccelerator.Core.Workspaces;
using CvAccelerator.Infrastructure.Applications;
using CvAccelerator.Infrastructure.Jobs;
using CvAccelerator.Infrastructure.Processes;
using CvAccelerator.Infrastructure.Prompts;
using CvAccelerator.Infrastructure.Workspaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<WorkspaceOptions>(configuration.GetSection(WorkspaceOptions.SectionName));
        services.AddOptions<JobsOptions>()
            .Bind(configuration.GetSection(JobsOptions.SectionName))
            .Validate(o => o.MaxConcurrency >= 1, "Jobs:MaxConcurrency must be at least 1.")
            .Validate(o => o.QueueCapacity >= 1, "Jobs:QueueCapacity must be at least 1.")
            .ValidateOnStart();

        services.Configure<ApplicationsOptions>(configuration.GetSection(ApplicationsOptions.SectionName));
        services.Configure<PromptsOptions>(configuration.GetSection(PromptsOptions.SectionName));

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IProcessRunner, CliWrapProcessRunner>();
        services.TryAddSingleton<IWorkspaceFactory, FileSystemWorkspaceFactory>();
        services.TryAddSingleton<InMemoryJobStore>();
        services.TryAddSingleton<IJobStore>(sp => sp.GetRequiredService<InMemoryJobStore>());
        services.TryAddSingleton<IJobQueue, ChannelJobQueue>();
        services.TryAddSingleton<PdfFileNameBuilder>();
        services.TryAddSingleton<RunningJobs>();
        services.TryAddSingleton<IJobCanceller>(sp => sp.GetRequiredService<RunningJobs>());

        services.TryAddSingleton<PostgresApplicationStore>();
        services.TryAddSingleton<SqliteApplicationStore>();
        services.TryAddSingleton<IApplicationStore>(sp => sp.GetRequiredService<IOptions<ApplicationsOptions>>().Value.Database switch
        {
            ApplicationDatabase.Sqlite => sp.GetRequiredService<SqliteApplicationStore>(),
            _ => sp.GetRequiredService<PostgresApplicationStore>(),
        });
        services.TryAddSingleton<IPromptStore, FilePromptStore>();

        services.AddHostedService<ApplicationsDatabaseInitializer>();
        services.AddHostedService<WorkspaceJanitorService>();
        services.AddHostedService<JobStoreCleanupService>();

        // Requires IPipelineRunner (AddCvCore). Validation runs first so a broken pipeline stops the start.
        services.AddHostedService<PipelineValidationService>();
        services.AddHostedService<JobProcessor>();

        return services;
    }
}
