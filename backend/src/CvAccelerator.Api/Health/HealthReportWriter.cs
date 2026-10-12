using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Api.Health;

/// <summary>Writes <c>{ status, checks: [{ name, status, description, durationMs }] }</c>.</summary>
public static class HealthReportWriter
{
    public sealed record HealthDto(HealthStatus Status, IReadOnlyList<HealthCheckDto> Checks);

    public sealed record HealthCheckDto(string Name, HealthStatus Status, string? Description, long DurationMs);

    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        var dto = new HealthDto(
            report.Status,
            [.. report.Entries.Select(e => new HealthCheckDto(
                e.Key,
                e.Value.Status,
                e.Value.Description ?? e.Value.Exception?.Message,
                (long)e.Value.Duration.TotalMilliseconds))]);

        var jsonOptions = context.RequestServices.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>();
        context.Response.ContentType = "application/json; charset=utf-8";
        return JsonSerializer.SerializeAsync(context.Response.Body, dto, jsonOptions.Value.SerializerOptions, context.RequestAborted);
    }
}
