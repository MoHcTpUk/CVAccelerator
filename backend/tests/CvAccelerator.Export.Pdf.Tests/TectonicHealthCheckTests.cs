using CvAccelerator.Core.Processes;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class TectonicHealthCheckTests
{
    [Fact]
    public async Task Version_Healthy()
    {
        var runner = new FakeProcessRunner(_ => new ProcessResult(0, "Tectonic 0.17.0\n", "", TimeSpan.Zero));

        var result = await Check(runner);

        result.Status.ShouldBe(HealthStatus.Healthy);
        result.Description.ShouldBe("Tectonic 0.17.0");
        var spec = runner.Specs.ShouldHaveSingleItem();
        spec.Arguments.ShouldBe(["--version"]);
        spec.Timeout.ShouldBe(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task NonZeroExit_Unhealthy()
    {
        var result = await Check(new FakeProcessRunner(_ => new ProcessResult(2, "", "bad", TimeSpan.Zero)));

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description.ShouldBe("Tectonic 'tectonic' завершился с кодом 2. bad");
    }

    [Fact]
    public async Task NotFound_UnhealthyWithPath()
    {
        var result = await Check(new FakeProcessRunner(spec => throw new ProcessStartException(spec)), "/missing/tectonic");

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description.ShouldBe("Tectonic не найден: '/missing/tectonic'. Установите Tectonic или проверьте Latex:Tectonic:ExecutablePath.");
        result.Exception.ShouldBeOfType<ProcessStartException>();
    }

    [Fact]
    public async Task Timeout_Unhealthy()
    {
        var result = await Check(new FakeProcessRunner(spec => throw new ProcessTimeoutException(spec, spec.Timeout!.Value, "", "")));

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description.ShouldBe("Tectonic 'tectonic' не ответил за 10 с.");
    }

    private static Task<HealthCheckResult> Check(IProcessRunner runner, string path = "tectonic") =>
        new TectonicHealthCheck(runner, Options.Create(new TectonicOptions { ExecutablePath = path }))
            .CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);
}
