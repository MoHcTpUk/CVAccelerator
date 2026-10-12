using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using CliWrap;
using CvAccelerator.Core.Processes;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Infrastructure.Processes;

public sealed partial class CliWrapProcessRunner(ILogger<CliWrapProcessRunner> logger) : IProcessRunner
{
    private const int MaxLoggedArgumentLength = 200;

    public async Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.FileName);

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        var command = Cli.Wrap(spec.FileName)
            .WithArguments(spec.Arguments)
            .WithValidation(CommandResultValidation.None)
            .WithStandardOutputPipe(PipeTarget.ToStringBuilder(stdout, Encoding.UTF8))
            .WithStandardErrorPipe(PipeTarget.ToStringBuilder(stderr, Encoding.UTF8));

        if (spec.WorkingDirectory is not null)
            command = command.WithWorkingDirectory(spec.WorkingDirectory);

        if (spec.Environment is { Count: > 0 })
            command = command.WithEnvironmentVariables(spec.Environment);

        if (spec.StandardInput is not null)
            command = command.WithStandardInputPipe(PipeSource.FromString(spec.StandardInput, Encoding.UTF8));

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (spec.Timeout is { } timeout)
            timeoutCts.CancelAfter(timeout);

        if (logger.IsEnabled(LogLevel.Debug))
            LogStarting(spec.FileName, FormatArguments(spec.Arguments));

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var result = await command.ExecuteAsync(timeoutCts.Token).ConfigureAwait(false);
            stopwatch.Stop();

            LogFinished(spec.FileName, result.ExitCode, stopwatch.ElapsedMilliseconds);
            return new ProcessResult(result.ExitCode, stdout.ToString(), stderr.ToString(), stopwatch.Elapsed);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested && spec.Timeout is not null)
        {
            stopwatch.Stop();
            LogTimedOut(spec.FileName, stopwatch.ElapsedMilliseconds);
            throw new ProcessTimeoutException(spec, spec.Timeout.Value, stdout.ToString(), stderr.ToString(), ex);
        }
        catch (Exception ex) when (IsStartFailure(ex))
        {
            throw new ProcessStartException(spec, ex);
        }
    }

    private static bool IsStartFailure(Exception ex) =>
        ex is Win32Exception || ex is InvalidOperationException { InnerException: Win32Exception };

    private static string FormatArguments(IReadOnlyList<string> arguments) =>
        string.Join(' ', arguments.Select(a =>
            a.Length > MaxLoggedArgumentLength ? $"\"{a[..MaxLoggedArgumentLength]}…\"" : $"\"{a}\""));

    [LoggerMessage(Level = LogLevel.Debug, Message = "Starting process {FileName} {Arguments}")]
    private partial void LogStarting(string fileName, string arguments);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Process {FileName} exited with code {ExitCode} in {ElapsedMs} ms")]
    private partial void LogFinished(string fileName, int exitCode, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Process {FileName} timed out after {ElapsedMs} ms and was killed")]
    private partial void LogTimedOut(string fileName, long elapsedMs);
}
