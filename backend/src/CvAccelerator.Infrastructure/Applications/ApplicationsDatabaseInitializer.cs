using CvAccelerator.Core.Applications;
using Microsoft.Extensions.Hosting;

namespace CvAccelerator.Infrastructure.Applications;

/// <summary>
/// Initializes the application database (creates or migrates its schema: the application history and the user's texts)
/// on startup, so an unreachable database or wrong credentials stop the start.
/// </summary>
public sealed class ApplicationsDatabaseInitializer(IApplicationStore store) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => store.InitializeAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
