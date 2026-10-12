using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CvAccelerator.Api.Errors;

/// <summary>Maps exceptions to ProblemDetails: request errors → 400, everything else → 500 (logged).</summary>
public sealed partial class ApiExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public const string InternalErrorDetail = "Внутренняя ошибка сервера";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, detail) = exception switch
        {
            BadRequestException ex => (StatusCodes.Status400BadRequest, ex.Message),
            BadHttpRequestException ex => (ex.StatusCode, BadHttpRequestDetail(ex)),
            _ => (StatusCodes.Status500InternalServerError, InternalErrorDetail),
        };

        if (status >= StatusCodes.Status500InternalServerError)
            LogUnhandled(httpContext.Request.Method, httpContext.Request.Path, exception);
        else
            LogBadRequest(httpContext.Request.Method, httpContext.Request.Path, detail);

        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails { Status = status, Detail = detail },
        }).ConfigureAwait(false);
    }

    /// <summary>The JSON parser message (path and position) when the body is malformed, otherwise the framework message (missing body, ...).</summary>
    private static string BadHttpRequestDetail(BadHttpRequestException exception)
    {
        for (var inner = exception.InnerException; inner is not null; inner = inner.InnerException)
        {
            if (inner is JsonException json)
                return $"Некорректный JSON в теле запроса: {json.Message}";
        }

        return $"Некорректный запрос: {exception.Message}";
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception for {Method} {Path}")]
    private partial void LogUnhandled(string method, string path, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Bad request {Method} {Path}: {Detail}")]
    private partial void LogBadRequest(string method, string path, string detail);
}
