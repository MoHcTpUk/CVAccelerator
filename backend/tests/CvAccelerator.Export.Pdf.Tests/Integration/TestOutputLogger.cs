using Microsoft.Extensions.Logging;

namespace CvAccelerator.Export.Pdf.Tests.Integration;

/// <summary>Writes log messages to the current test output (fit attempts, final layout).</summary>
internal sealed class TestOutputLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
            return;

        IntegrationLog.Write($"[{logLevel}] {typeof(T).Name}: {formatter(state, exception)}");
    }
}

/// <summary>Test output plus TestResults/export-pdf/integration.log (readable after a passing run).</summary>
internal static class IntegrationLog
{
    private static readonly Lock Sync = new();

    public static string FilePath => Path.Combine(TestPaths.ResultsDirectory.FullName, "integration.log");

    public static void Write(string message)
    {
        var test = TestContext.Current.Test?.TestDisplayName ?? "?";
        TestContext.Current.TestOutputHelper?.WriteLine(message);

        lock (Sync)
            File.AppendAllText(FilePath, $"{DateTime.Now:HH:mm:ss.fff} [{test}] {message}{Environment.NewLine}");
    }
}
