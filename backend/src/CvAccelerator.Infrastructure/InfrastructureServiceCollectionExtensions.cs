using CvAccelerator.Core.Applications;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Sources;
using CvAccelerator.Core.UserTexts;
using CvAccelerator.Core.Workspaces;
using CvAccelerator.Infrastructure.Applications;
using CvAccelerator.Infrastructure.Database;
using CvAccelerator.Infrastructure.Jobs;
using CvAccelerator.Infrastructure.Processes;
using CvAccelerator.Infrastructure.Sources;
using CvAccelerator.Infrastructure.UserTexts;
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

        services.AddOptions<ApplicationsOptions>()
            .Bind(configuration.GetSection(ApplicationsOptions.SectionName))
            .Validate(o => o.IgnoredAfter > TimeSpan.Zero, "Applications:IgnoredAfter must be positive.")
            .Validate(o => o.IgnoredCheckInterval > TimeSpan.Zero, "Applications:IgnoredCheckInterval must be positive.")
            .ValidateOnStart();
        services.Configure<PromptsOptions>(configuration.GetSection(PromptsOptions.SectionName));
        services.Configure<AchievementsOptions>(configuration.GetSection(AchievementsOptions.SectionName));

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IProcessRunner, CliWrapProcessRunner>();
        services.TryAddSingleton<IWorkspaceFactory, FileSystemWorkspaceFactory>();
        services.TryAddSingleton<InMemoryJobStore>();
        services.TryAddSingleton<IJobStore>(sp => sp.GetRequiredService<InMemoryJobStore>());
        services.TryAddSingleton<IJobQueue, ChannelJobQueue>();
        services.TryAddSingleton<PdfFileNameBuilder>();
        services.TryAddSingleton<RunningJobs>();
        services.TryAddSingleton<IJobCanceller>(sp => sp.GetRequiredService<RunningJobs>());

        // One database keeps the application history and the user's texts; the unused one is never created.
        services.TryAddSingleton<PostgresDatabase>();
        services.TryAddSingleton<SqliteDatabase>();
        services.TryAddSingleton<PostgresApplicationStore>();
        services.TryAddSingleton<SqliteApplicationStore>();
        services.TryAddSingleton<IApplicationStore>(sp =>
            UsesSqlite(sp) ? sp.GetRequiredService<SqliteApplicationStore>() : sp.GetRequiredService<PostgresApplicationStore>());
        services.TryAddSingleton<PostgresUserTextStore>();
        services.TryAddSingleton<SqliteUserTextStore>();
        services.TryAddSingleton<IUserTextStore>(sp =>
            UsesSqlite(sp) ? sp.GetRequiredService<SqliteUserTextStore>() : sp.GetRequiredService<PostgresUserTextStore>());
        // PostgreSQL only: the sources are not kept in SQLite.
        services.TryAddSingleton<ISourceStore, PostgresSourceStore>();

        // The database first: the import and the ignored marks write to it.
        services.AddHostedService<ApplicationsDatabaseInitializer>();
        services.AddHostedService<LegacyFileImporter>();
        services.AddHostedService<IgnoredApplicationsService>();
        services.AddHostedService<WorkspaceJanitorService>();
        services.AddHostedService<JobStoreCleanupService>();

        // Requires IPipelineRunner (AddCvCore). Validation runs first so a broken pipeline stops the start.
        services.AddHostedService<PipelineValidationService>();
        services.AddHostedService<JobProcessor>();

        return services;
    }

    private static bool UsesSqlite(IServiceProvider services) =>
        services.GetRequiredService<IOptions<ApplicationsOptions>>().Value.Database == ApplicationDatabase.Sqlite;
}
