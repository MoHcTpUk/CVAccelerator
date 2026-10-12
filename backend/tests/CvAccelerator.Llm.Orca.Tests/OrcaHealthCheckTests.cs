using CvAccelerator.Core.Processes;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CvAccelerator.Llm.Orca.Tests;

public sealed class OrcaHealthCheckTests : IDisposable
{
    private readonly OrcaHarness _h = new();

    public OrcaHealthCheckTests() => _h.Orca.On("terminal list", Fixtures.Read("terminal-list-empty.json"));

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task Healthy_WhenReachableAndWorkspaceRegistered()
    {
        var result = await Check();

        result.Status.ShouldBe(HealthStatus.Healthy);
        result.Description.ShouldBe($"Orca 1.4.221, рабочая папка {_h.Workspace}");
        _h.Orca.Commands.ShouldBe(["status", "terminal list"]);
        FakeOrca.Arg(_h.Orca.Calls[1], "--worktree").ShouldBe($"path:{_h.Workspace}");
    }

    [Fact]
    public async Task Unhealthy_WhenRuntimeNotReachable()
    {
        _h.Orca.Clear("status").On("status", Fixtures.Edit("status.json", root => root["result"]!["runtime"]!["reachable"] = false));

        var result = await Check();

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description.ShouldBe("Orca не запущена: запустите приложение Orca");
    }

    [Fact]
    public async Task Unhealthy_WhenExecutableNotFound()
    {
        _h.Options.ExecutablePath = "/nope/orca";
        _h.Orca.Clear("status").On("status", (spec, _) => throw new ProcessStartException(spec));

        var result = await Check();

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description.ShouldBe("orca не найден: '/nope/orca'. Установите Orca или проверьте Orca:ExecutablePath");
    }

    [Fact]
    public async Task Unhealthy_WhenWorkspaceMissing()
    {
        _h.Options.WorkspacePath = Path.Combine(_h.Workspace, "missing");

        var result = await Check();

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description!.ShouldStartWith("Рабочая папка воркеров не настроена: запустите scripts/orca-setup-workspace.sh");
    }

    [Fact]
    public async Task Unhealthy_WhenSelectorDoesNotResolve()
    {
        _h.Orca.Clear("terminal list").On("terminal list", Fixtures.Read("worker-start-failed-selector-not-found.json"), exitCode: 1);

        var result = await Check();

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description!.ShouldStartWith("Рабочая папка воркеров не настроена");
        result.Description.ShouldContain("не найден в Orca");
    }

    [Fact]
    public async Task Unhealthy_WhenCommandTimesOut()
    {
        _h.Orca.Clear("status").On("status", (spec, _) => throw new ProcessTimeoutException(spec, spec.Timeout!.Value, "", ""));

        var result = await Check();

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description.ShouldBe("Orca CLI не ответил за 5 с (команда 'status')");
    }

    private Task<HealthCheckResult> Check() =>
        new OrcaHealthCheck(_h.Cli(), Microsoft.Extensions.Options.Options.Create(_h.Options))
            .CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);
}
