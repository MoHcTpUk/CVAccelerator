using System.Text.Json.Serialization;
using CvAccelerator.Adaptation;
using CvAccelerator.Api.Endpoints;
using CvAccelerator.Api.Configuration;
using CvAccelerator.Api.Errors;
using CvAccelerator.Api.Health;
using CvAccelerator.Api.Logging;
using CvAccelerator.Core;
using CvAccelerator.Export.Pdf;
using CvAccelerator.Infrastructure;
using CvAccelerator.Llm.OpenRouter;
using CvAccelerator.Llm.Orca;
using CvAccelerator.Rendering.Latex;
using CvAccelerator.Scoring;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Serilog;

// Before the builder: its configuration reads environment variables when it is created.
DotEnvLoader.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, configuration) => configuration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddCvCore(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCvAdaptation(builder.Configuration);
// LLM providers, listed in the UI in this order. Orca is off where it cannot run (Docker: Orca:Enabled=false).
var orcaEnabled = builder.Configuration.IsOrcaEnabled();
if (orcaEnabled)
    builder.Services.AddOrcaLlmClient(builder.Configuration);
builder.Services.AddOpenRouterLlmClient(builder.Configuration);
builder.Services.AddLatexRendering(builder.Configuration);
builder.Services.AddPdfExport(builder.Configuration);
builder.Services.AddCvScoring();

// On shutdown the Orca client must have time to stop its worker and close the terminal.
if (orcaEnabled)
{
    builder.Services.AddOptions<HostOptions>()
        .Configure<IOptions<OrcaOptions>>((host, orca) =>
        {
            var required = orca.Value.CleanupTimeout + TimeSpan.FromSeconds(10);
            if (host.ShutdownTimeout < required)
                host.ShutdownTimeout = required;
        });
}

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// Malformed request bodies throw BadHttpRequestException (handled below) in every environment, not only Development.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

var healthChecks = builder.Services.AddHealthChecks();
if (orcaEnabled)
    healthChecks.AddCheck<OrcaHealthCheck>("orca");
healthChecks
    .AddCheck<OpenRouterHealthCheck>("openrouter")
    .AddCheck<TectonicHealthCheck>("tectonic");

var app = builder.Build();

// Request logging goes first so it records the final status code produced by the exception handler.
app.UseSerilogRequestLogging(options => options.GetLevel = RequestLogLevel.Get);
app.UseExceptionHandler();
app.UseStatusCodePages();

// SPA build (part 7) is served from wwwroot.
app.UseDefaultFiles();
app.UseStaticFiles();

var api = app.MapGroup("/api");
api.MapProvidersEndpoints();
api.MapJobsEndpoints();
api.MapCvEndpoints();
api.MapApplicationsEndpoints();
api.MapPromptsEndpoints();
api.MapProfileEndpoints();
api.MapSourcesEndpoints();
// Unknown API routes are 404 ProblemDetails, never the SPA's index.html.
api.Map("/{**path}", () => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: "Ресурс API не найден"));

app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthReportWriter.WriteAsync });

app.MapFallbackToFile("index.html");

app.Run();

public partial class Program
{
}
