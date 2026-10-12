using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class ServiceRegistrationTests
{
    [Fact]
    public void AddPdfExport_RegistersServicesAndBindsOptions()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Latex:Tectonic:ExecutablePath"] = "/usr/bin/tectonic",
                ["Latex:Tectonic:CacheDirectory"] = "cache",
                ["Latex:Tectonic:OnlyCached"] = "true",
                ["Latex:Tectonic:CompileTimeout"] = "00:00:45",
                ["Latex:Tectonic:WarmUpOnStartup"] = "false",
                ["Latex:Fit:MaxAttempts"] = "4",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<IProcessRunner>(new FakeProcessRunner(_ => throw new InvalidOperationException()));
        services.AddSingleton<ILatexRenderer>(new FakeRenderer());

        services.AddPdfExport(configuration);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        var tectonic = provider.GetRequiredService<IOptions<TectonicOptions>>().Value;
        tectonic.ExecutablePath.ShouldBe("/usr/bin/tectonic");
        tectonic.CacheDirectory.ShouldBe("cache");
        tectonic.OnlyCached.ShouldBeTrue();
        tectonic.CompileTimeout.ShouldBe(TimeSpan.FromSeconds(45));
        tectonic.WarmUpOnStartup.ShouldBeFalse();
        provider.GetRequiredService<IOptions<FitOptions>>().Value.MaxAttempts.ShouldBe(4);

        provider.GetRequiredService<ILatexCompiler>().ShouldBeOfType<TectonicCompiler>();
        provider.GetServices<IFitStrategy>().Select(s => s.Name).ShouldBe(["compact-spacing", "shrink-margins", "shrink-font"]);
        provider.GetRequiredService<OnePageFitter>().ShouldNotBeNull();
        provider.GetRequiredService<TectonicHealthCheck>().ShouldNotBeNull();
        provider.GetServices<IPipelineStep>().ShouldHaveSingleItem().ShouldBeOfType<ExportPdfStep>();
        provider.GetServices<IHostedService>().ShouldHaveSingleItem().ShouldBeOfType<TectonicWarmupService>();
    }

    [Fact]
    public void AddPdfExport_Defaults()
    {
        var services = new ServiceCollection();
        services.AddPdfExport(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var tectonic = provider.GetRequiredService<IOptions<TectonicOptions>>().Value;
        tectonic.ExecutablePath.ShouldBe("tectonic");
        tectonic.CacheDirectory.ShouldBe("");
        tectonic.OnlyCached.ShouldBeFalse();
        tectonic.CompileTimeout.ShouldBe(TimeSpan.FromMinutes(2));
        tectonic.WarmUpOnStartup.ShouldBeTrue();
        provider.GetRequiredService<IOptions<FitOptions>>().Value.MaxAttempts.ShouldBe(10);
    }

    [Fact]
    public async Task Warmup_CompilesTemplateDocument_AndSwallowsErrors()
    {
        var renderer = new FakeRenderer();
        var compiler = new FakeCompiler(new LatexCompilationException("no network"));
        var service = new TectonicWarmupService(
            renderer, compiler, Options.Create(new TectonicOptions()), NullLogger<TectonicWarmupService>.Instance);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await service.ExecuteTask!;

        renderer.Layouts.ShouldBe([LayoutOptions.Default]);
        compiler.Documents.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Warmup_Disabled_DoesNothing()
    {
        var compiler = new FakeCompiler(1);
        var service = new TectonicWarmupService(
            new FakeRenderer(), compiler, Options.Create(new TectonicOptions { WarmUpOnStartup = false }), NullLogger<TectonicWarmupService>.Instance);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await service.ExecuteTask!;

        compiler.Documents.ShouldBeEmpty();
    }
}
