using CvAccelerator.Adaptation.Llm;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CvAccelerator.Api.Tests;

/// <summary>
/// Test host: a temporary workspace root, application database and prompts folder, no Tectonic warm-up, fake health checks and, optionally, a fake LLM.
/// Pipeline defaults to the configured "adapt, render-latex, export-pdf"; <see cref="LlmFree"/> swaps the first step.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly Dictionary<string, string?> _settings;
    private readonly DirectoryInfo _workspaceRoot = Directory.CreateTempSubdirectory("cvacc-api-tests-");
    private readonly DirectoryInfo _dataRoot = Directory.CreateTempSubdirectory("cvacc-api-data-");

    public ApiFactory(ILlmClient? llm = null, IDictionary<string, string?>? settings = null)
    {
        Llm = llm;
        _settings = new Dictionary<string, string?>
        {
            ["Workspace:Root"] = _workspaceRoot.FullName,
            ["Applications:DatabasePath"] = Path.Combine(_dataRoot.FullName, "applications.db"),
            ["Prompts:Directory"] = Path.Combine(_dataRoot.FullName, "prompts"),
            ["Latex:Tectonic:WarmUpOnStartup"] = "false",
            ["Serilog:MinimumLevel:Default"] = "Warning",
        };

        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
            _settings[key] = value;
    }

    /// <summary>Settings of the LLM-free pipeline "copy-base-cv, render-latex, export-pdf".</summary>
    public static Dictionary<string, string?> LlmFree => new() { ["Pipeline:Steps:0"] = "copy-base-cv" };

    public ILlmClient? Llm { get; }

    public DirectoryInfo WorkspaceRoot => _workspaceRoot;

    public HealthCheckResult OrcaHealth { get; set; } = HealthCheckResult.Healthy("Orca 1.0 (fake)");

    public HealthCheckResult TectonicHealth { get; set; } = HealthCheckResult.Healthy("Tectonic 0.0 (fake)");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (key, value) in _settings)
            builder.UseSetting(key, value);

        builder.ConfigureTestServices(services =>
        {
            if (Llm is not null)
            {
                services.RemoveAll<ILlmClient>();
                services.AddSingleton(Llm);
            }

            services.Configure<HealthCheckServiceOptions>(options =>
            {
                options.Registrations.Clear();
                options.Registrations.Add(new HealthCheckRegistration(
                    "orca", _ => new DelegateHealthCheck(() => OrcaHealth), null, null));
                options.Registrations.Add(new HealthCheckRegistration(
                    "tectonic", _ => new DelegateHealthCheck(() => TectonicHealth), null, null));
            });
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var directory in new[] { _workspaceRoot, _dataRoot })
        {
            try
            {
                directory.Delete(recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private sealed class DelegateHealthCheck(Func<HealthCheckResult> result) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(result());
    }
}
