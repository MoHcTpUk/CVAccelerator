using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.Orca;

/// <summary>
/// Healthy when <c>orca status</c> reports a reachable runtime, the workers' folder exists and its worktree selector
/// resolves (<c>terminal list --worktree</c>, creates nothing).
/// </summary>
public sealed class OrcaHealthCheck(OrcaCli cli, IOptions<OrcaOptions> options) : IHealthCheck
{
    public const string WorkspaceNotConfigured =
        "Рабочая папка воркеров не настроена: запустите scripts/orca-setup-workspace.sh";

    public const string NotRunning = "Orca не запущена: запустите приложение Orca";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        try
        {
            var status = await cli.StatusAsync(cancellationToken).ConfigureAwait(false);
            if (!status.Reachable)
                return HealthCheckResult.Unhealthy(NotRunning);

            var workspace = o.GetWorkspacePath();
            if (!Directory.Exists(workspace))
                return HealthCheckResult.Unhealthy($"{WorkspaceNotConfigured} ({workspace})");

            await cli.ListTerminalsAsync(o.GetWorktreeSelector(), cancellationToken).ConfigureAwait(false);

            return HealthCheckResult.Healthy(
                $"Orca {status.AppVersion}, рабочая папка {workspace}",
                new Dictionary<string, object> { ["appVersion"] = status.AppVersion ?? "", ["workspace"] = workspace });
        }
        catch (OrcaInvocationException ex) when (ex.InnerException is Core.Processes.ProcessStartException)
        {
            return HealthCheckResult.Unhealthy($"orca не найден: '{o.ExecutablePath}'. Установите Orca или проверьте Orca:ExecutablePath", ex);
        }
        catch (OrcaInvocationException ex) when (ex.ErrorCode == "selector_not_found")
        {
            return HealthCheckResult.Unhealthy($"{WorkspaceNotConfigured} (селектор {o.GetWorktreeSelector()} не найден в Orca)", ex);
        }
        catch (OrcaInvocationException ex)
        {
            return HealthCheckResult.Unhealthy(ex.Message, ex);
        }
    }
}
