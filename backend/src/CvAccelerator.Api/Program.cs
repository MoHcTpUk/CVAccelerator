using CvAccelerator.Adaptation;
using CvAccelerator.Core;
using CvAccelerator.Export.Pdf;
using CvAccelerator.Infrastructure;
using CvAccelerator.Llm.Orca;
using CvAccelerator.Rendering.Latex;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, configuration) => configuration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddCvCore(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCvAdaptation(builder.Configuration);
builder.Services.AddOrcaLlmClient(builder.Configuration);
builder.Services.AddLatexRendering(builder.Configuration);
builder.Services.AddPdfExport(builder.Configuration);

var app = builder.Build();

app.UseSerilogRequestLogging();

// Temporary stub; real checks (orca, tectonic) come with the API part.
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));

app.Run();

public partial class Program
{
}
