using CvAccelerator.Core.Applications;
using Microsoft.Extensions.Hosting;

namespace CvAccelerator.Infrastructure.Applications;

/// <summary>
/// Migrates the application database (and imports the former SQLite store) on startup, so an unreachable database or
/// wrong credentials stop the start.
/// </summary>
public sealed class ApplicationsDatabaseInitializer(IApplicationStore store) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => store.InitializeAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
