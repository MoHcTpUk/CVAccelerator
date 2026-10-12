using System.Globalization;
using CvAccelerator.Core.Processes;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf;

/// <summary>Runs <c>tectonic --version</c>: Healthy with the version, Unhealthy with the path and the reason.</summary>
public sealed class TectonicHealthCheck(IProcessRunner processRunner, IOptions<TectonicOptions> options) : IHealthCheck
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var path = options.Value.ExecutablePath;
        var spec = new ProcessSpec { FileName = path, Arguments = ["--version"], Timeout = Timeout };

        try
        {
            var result = await processRunner.RunAsync(spec, cancellationToken).ConfigureAwait(false);
            if (result.ExitCode == 0)
                return HealthCheckResult.Healthy(result.StandardOutput.Trim());

            return HealthCheckResult.Unhealthy(
                $"Tectonic '{path}' завершился с кодом {result.ExitCode}. {result.StandardError.Trim()}".TrimEnd());
        }
        catch (ProcessStartException ex)
        {
            return HealthCheckResult.Unhealthy($"Tectonic не найден: '{path}'. Установите Tectonic или проверьте Latex:Tectonic:ExecutablePath.", ex);
        }
        catch (ProcessTimeoutException ex)
        {
            return HealthCheckResult.Unhealthy(string.Create(CultureInfo.InvariantCulture, $"Tectonic '{path}' не ответил за {Timeout.TotalSeconds:0} с."), ex);
        }
    }
}
