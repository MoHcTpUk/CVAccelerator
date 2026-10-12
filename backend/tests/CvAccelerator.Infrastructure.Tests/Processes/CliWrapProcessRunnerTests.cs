using System.Diagnostics;
using CvAccelerator.Core.Processes;
using CvAccelerator.Infrastructure.Processes;
using Microsoft.Extensions.Logging.Abstractions;

namespace CvAccelerator.Infrastructure.Tests.Processes;

public sealed class CliWrapProcessRunnerTests
{
    private readonly CliWrapProcessRunner _runner = new(NullLogger<CliWrapProcessRunner>.Instance);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NonZeroExitCode_IsReturnedWithoutException()
    {
        SkipOnWindows();

        var result = await _runner.RunAsync(Sh("exit 3"), Ct);

        result.ExitCode.ShouldBe(3);
    }

    [Fact]
    public async Task CapturesStandardOutputAndError()
    {
        SkipOnWindows();

        var result = await _runner.RunAsync(Sh("echo out; echo 'ошибка' >&2"), Ct);

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.ShouldBe("out\n");
        result.StandardError.ShouldBe("ошибка\n");
        result.Duration.ShouldBeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public async Task ArgumentsArePassedAsList()
    {
        SkipOnWindows();

        var result = await _runner.RunAsync(
            new ProcessSpec { FileName = "printf", Arguments = ["%s|", "a b", "'c'", "$HOME"] }, Ct);

        result.StandardOutput.ShouldBe("a b|'c'|$HOME|");
    }

    [Fact]
    public async Task StandardInput_IsPassed()
    {
        SkipOnWindows();

        var result = await _runner.RunAsync(new ProcessSpec { FileName = "cat", StandardInput = "привет\nworld" }, Ct);

        result.StandardOutput.ShouldBe("привет\nworld");
    }

    [Fact]
    public async Task WorkingDirectory_IsUsed()
    {
        SkipOnWindows();
        var dir = Directory.CreateTempSubdirectory("cva-test-");
        try
        {
            var result = await _runner.RunAsync(new ProcessSpec { FileName = "pwd", WorkingDirectory = dir.FullName }, Ct);

            Path.GetFileName(result.StandardOutput.Trim()).ShouldBe(dir.Name);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Timeout_KillsProcessAndThrows()
    {
        SkipOnWindows();
        var stopwatch = Stopwatch.StartNew();

        var ex = await Should.ThrowAsync<ProcessTimeoutException>(() => _runner.RunAsync(
            Sh("echo partial; sleep 10") with { Timeout = TimeSpan.FromMilliseconds(300) }, Ct));

        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3));
        ex.Timeout.ShouldBe(TimeSpan.FromMilliseconds(300));
        ex.Spec.FileName.ShouldBe("sh");
        ex.PartialStandardOutput.ShouldBe("partial\n");
    }

    [Fact]
    public async Task ExternalCancellation_ThrowsOperationCanceled()
    {
        SkipOnWindows();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromMilliseconds(300));
        var stopwatch = Stopwatch.StartNew();

        await Should.ThrowAsync<OperationCanceledException>(() => _runner.RunAsync(
            new ProcessSpec { FileName = "sleep", Arguments = ["10"], Timeout = TimeSpan.FromSeconds(30) }, cts.Token));

        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task EnvironmentVariables_AreSetAndRemoved()
    {
        SkipOnWindows();
        const string removed = "CVA_TEST_REMOVED_VAR";
        Environment.SetEnvironmentVariable(removed, "inherited");
        try
        {
            var result = await _runner.RunAsync(new ProcessSpec
            {
                FileName = "/usr/bin/env",
                Environment = new Dictionary<string, string?> { ["CVA_TEST_SET_VAR"] = "value 1", [removed] = null },
            }, Ct);

            var lines = result.StandardOutput.Split('\n');
            lines.ShouldContain("CVA_TEST_SET_VAR=value 1");
            lines.ShouldNotContain(l => l.StartsWith(removed + "=", StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable(removed, null);
        }
    }

    [Fact]
    public async Task MissingExecutable_ThrowsProcessStartException()
    {
        SkipOnWindows();

        var ex = await Should.ThrowAsync<ProcessStartException>(() =>
            _runner.RunAsync(new ProcessSpec { FileName = "cva-definitely-missing-executable" }, Ct));

        ex.Spec.FileName.ShouldBe("cva-definitely-missing-executable");
    }

    private static ProcessSpec Sh(string script) => new() { FileName = "sh", Arguments = ["-c", script] };

    private static void SkipOnWindows()
    {
        if (OperatingSystem.IsWindows())
            Assert.Skip("Process tests require a Unix shell.");
    }
}
