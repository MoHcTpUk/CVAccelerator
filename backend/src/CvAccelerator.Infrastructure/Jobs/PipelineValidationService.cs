using CvAccelerator.Core.Pipeline;
using Microsoft.Extensions.Hosting;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>Validates the configured pipeline on startup: a misconfigured chain stops the host with a clear error.</summary>
public sealed class PipelineValidationService(IPipelineRunner runner) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        runner.Validate();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
