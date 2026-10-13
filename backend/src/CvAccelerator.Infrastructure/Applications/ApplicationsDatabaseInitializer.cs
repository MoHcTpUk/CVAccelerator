using CvAccelerator.Core.Applications;
using Microsoft.Extensions.Hosting;

namespace CvAccelerator.Infrastructure.Applications;

/// <summary>Creates the application database on startup, so a bad path or missing permissions stop the start.</summary>
public sealed class ApplicationsDatabaseInitializer(IApplicationStore store) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => store.InitializeAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
