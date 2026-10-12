namespace CvAccelerator.Core.Processes;

public sealed record ProcessSpec
{
    public required string FileName { get; init; }

    /// <summary>Arguments are passed as a list; no shell quoting is involved.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    public string? WorkingDirectory { get; init; }

    public TimeSpan? Timeout { get; init; }

    /// <summary>Environment overrides. A <c>null</c> value removes the variable.</summary>
    public IReadOnlyDictionary<string, string?>? Environment { get; init; }

    public string? StandardInput { get; init; }
}

public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError, TimeSpan Duration);

public interface IProcessRunner
{
    /// <summary>Runs a process to completion. A non-zero exit code is not an error: the caller interprets it.</summary>
    /// <exception cref="ProcessTimeoutException">The process exceeded <see cref="ProcessSpec.Timeout"/> and was killed.</exception>
    /// <exception cref="ProcessStartException">The executable was not found or could not be started.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct = default);
}
