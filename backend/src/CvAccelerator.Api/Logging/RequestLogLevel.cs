using Serilog.Events;

namespace CvAccelerator.Api.Logging;

/// <summary>
/// Level for Serilog request logging. The UI polls <c>GET /api/jobs/{id}</c> every second and <c>/health</c> every
/// 30 s, so successful GETs go to Debug; everything else stays visible at Information (Error for 5xx).
/// </summary>
public static class RequestLogLevel
{
    public static LogEventLevel Get(HttpContext context, double elapsedMs, Exception? exception)
    {
        if (exception is not null || context.Response.StatusCode >= StatusCodes.Status500InternalServerError)
            return LogEventLevel.Error;

        return HttpMethods.IsGet(context.Request.Method) && context.Response.StatusCode < StatusCodes.Status400BadRequest
            ? LogEventLevel.Debug
            : LogEventLevel.Information;
    }
}
