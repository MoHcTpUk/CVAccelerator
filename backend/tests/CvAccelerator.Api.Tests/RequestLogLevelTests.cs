using CvAccelerator.Api.Logging;
using Microsoft.AspNetCore.Http;
using Serilog.Events;

namespace CvAccelerator.Api.Tests;

/// <summary>Regression (part 8): job polling flooded the production log with one Information line per second.</summary>
public sealed class RequestLogLevelTests
{
    [Theory]
    [InlineData("GET", 200, LogEventLevel.Debug)]
    [InlineData("GET", 304, LogEventLevel.Debug)]
    [InlineData("GET", 404, LogEventLevel.Information)]
    [InlineData("GET", 409, LogEventLevel.Information)]
    [InlineData("POST", 202, LogEventLevel.Information)]
    [InlineData("POST", 400, LogEventLevel.Information)]
    [InlineData("GET", 503, LogEventLevel.Error)]
    [InlineData("POST", 500, LogEventLevel.Error)]
    public void Level_DependsOnMethodAndStatus(string method, int status, LogEventLevel expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Response.StatusCode = status;

        RequestLogLevel.Get(context, 1, null).ShouldBe(expected);
    }

    [Fact]
    public void Exception_IsError()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";

        RequestLogLevel.Get(context, 1, new InvalidOperationException()).ShouldBe(LogEventLevel.Error);
    }
}
