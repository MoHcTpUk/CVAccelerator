using System.Text;
using CvAccelerator.Core.IO;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf.Tests;

public sealed class TectonicCompilerTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("cvacc-compiler-");

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public async Task Compile_CopiesAssetsWritesSourceAndRunsTectonic()
    {
        var assets = CreateAssets();
        var output = new DirectoryInfo(Path.Combine(_root.FullName, "latex"));
        var runner = new FakeProcessRunner(spec =>
        {
            File.WriteAllBytes(Path.Combine(spec.WorkingDirectory!, "cv.pdf"), [1, 2, 3]);
            return new ProcessResult(0, "", "", TimeSpan.FromSeconds(1));
        });

        var pdf = await CreateCompiler(runner).CompileAsync(new LatexDocument("\\document ș", assets, LayoutOptions.Default), output, TestContext.Current.CancellationToken);

        pdf.ShouldBe([1, 2, 3]);
        File.Exists(Path.Combine(output.FullName, "resume.cls")).ShouldBeTrue();
        File.Exists(Path.Combine(output.FullName, "fonts", "font.otf")).ShouldBeTrue();
        File.Exists(Path.Combine(output.FullName, "cv.tex.scriban")).ShouldBeFalse();
        File.Exists(Path.Combine(output.FullName, "README.md")).ShouldBeFalse();
        var source = File.ReadAllBytes(Path.Combine(output.FullName, "cv.tex"));
        source.ShouldBe(new UTF8Encoding(false).GetBytes("\\document ș"));

        var spec = runner.Specs.ShouldHaveSingleItem();
        spec.FileName.ShouldBe("tectonic");
        spec.Arguments.ShouldBe(["-X", "compile", "cv.tex", "--outdir", output.FullName, "--keep-logs", "--untrusted"]);
        spec.WorkingDirectory.ShouldBe(output.FullName);
        spec.Timeout.ShouldBe(TimeSpan.FromMinutes(2));
        spec.Environment.ShouldBeNull();
    }

    [Fact]
    public void Spec_OnlyCachedAndCacheDirectory()
    {
        var compiler = CreateCompiler(
            new FakeProcessRunner(_ => throw new InvalidOperationException()),
            new TectonicOptions { ExecutablePath = "/opt/tectonic", OnlyCached = true, CacheDirectory = "~/tectonic-cache", CompileTimeout = TimeSpan.FromSeconds(30) });

        var spec = compiler.CreateSpec("/work/latex");

        spec.FileName.ShouldBe("/opt/tectonic");
        spec.Arguments[^1].ShouldBe("--only-cached");
        spec.Timeout.ShouldBe(TimeSpan.FromSeconds(30));
        spec.Environment.ShouldNotBeNull();
        spec.Environment["TECTONIC_CACHE_DIR"].ShouldBe(PathResolver.Resolve("~/tectonic-cache"));
    }

    [Fact]
    public async Task NonZeroExit_ThrowsWithParsedLog()
    {
        var assets = CreateAssets();
        var runner = new FakeProcessRunner(spec =>
        {
            File.WriteAllText(Path.Combine(spec.WorkingDirectory!, "cv.log"), "! Undefined control sequence.\nl.2 \\oops\n");
            return new ProcessResult(1, "", "error: cv.tex:2: Undefined control sequence\n", TimeSpan.FromSeconds(1));
        });

        var ex = await Should.ThrowAsync<LatexCompilationException>(() =>
            CreateCompiler(runner).CompileAsync(new LatexDocument("a\n\\oops\nb", assets, LayoutOptions.Default), _root, TestContext.Current.CancellationToken));

        ex.Step.ShouldBe("export-pdf");
        ex.Message.ShouldBe("Ошибка компиляции LaTeX: Undefined control sequence (строка 2)");
        ex.Details.ShouldNotBeNull();
        ex.Details.ShouldContain(@">    2: \oops");
    }

    [Fact]
    public async Task StaleLogFromPreviousAttempt_IsNotUsed()
    {
        var assets = CreateAssets();
        File.WriteAllText(Path.Combine(_root.FullName, "cv.log"), "! Old error.\nl.1 x\n");
        var runner = new FakeProcessRunner(_ => new ProcessResult(1, "", "error: fresh failure\n", TimeSpan.Zero));

        var ex = await Should.ThrowAsync<LatexCompilationException>(() =>
            CreateCompiler(runner).CompileAsync(new LatexDocument("x", assets, LayoutOptions.Default), _root, TestContext.Current.CancellationToken));

        ex.Message.ShouldBe("Ошибка компиляции LaTeX: fresh failure");
    }

    /// <summary>Regression (part 8): an empty cache with OnlyCached gave a bare "failed to open input file" error.</summary>
    [Fact]
    public async Task OnlyCached_WithoutLog_HintsToWarmUpCache()
    {
        var assets = CreateAssets();
        var runner = new FakeProcessRunner(_ =>
            new ProcessResult(1, "", "error: failed to open input file \"tectonic-format-latex.tex\"\n", TimeSpan.Zero));

        var ex = await Should.ThrowAsync<LatexCompilationException>(() =>
            CreateCompiler(runner, new TectonicOptions { OnlyCached = true })
                .CompileAsync(new LatexDocument("x", assets, LayoutOptions.Default), _root, TestContext.Current.CancellationToken));

        ex.Message.ShouldStartWith(TectonicCompiler.OnlyCachedHint);
        ex.Message.ShouldEndWith("Ошибка компиляции LaTeX: failed to open input file \"tectonic-format-latex.tex\"");
    }

    [Fact]
    public async Task ProcessStartFailure_TectonicNotFound()
    {
        var assets = CreateAssets();
        var runner = new FakeProcessRunner(spec => throw new ProcessStartException(spec));

        var ex = await Should.ThrowAsync<LatexCompilationException>(() =>
            CreateCompiler(runner, new TectonicOptions { ExecutablePath = "no-tectonic" })
                .CompileAsync(new LatexDocument("x", assets, LayoutOptions.Default), _root, TestContext.Current.CancellationToken));

        ex.Message.ShouldBe("Tectonic не найден: 'no-tectonic'. Проверьте Latex:Tectonic:ExecutablePath.");
        ex.InnerException.ShouldBeOfType<ProcessStartException>();
    }

    [Fact]
    public async Task Timeout_HasSecondsInMessage()
    {
        var assets = CreateAssets();
        var runner = new FakeProcessRunner(spec => throw new ProcessTimeoutException(spec, spec.Timeout!.Value, "", "partial"));

        var ex = await Should.ThrowAsync<LatexCompilationException>(() =>
            CreateCompiler(runner, new TectonicOptions { CompileTimeout = TimeSpan.FromSeconds(90) })
                .CompileAsync(new LatexDocument("x", assets, LayoutOptions.Default), _root, TestContext.Current.CancellationToken));

        ex.Message.ShouldBe("Компиляция LaTeX не уложилась в 90 с");
        ex.Details.ShouldBe("partial");
    }

    [Fact]
    public async Task MissingAssetsDirectory_Throws()
    {
        var runner = new FakeProcessRunner(_ => throw new InvalidOperationException());

        var ex = await Should.ThrowAsync<LatexCompilationException>(() =>
            CreateCompiler(runner).CompileAsync(new LatexDocument("x", Path.Combine(_root.FullName, "nope"), LayoutOptions.Default), _root, TestContext.Current.CancellationToken));

        ex.Message.ShouldStartWith("Папка ресурсов шаблона LaTeX не найдена");
        runner.Specs.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExitZeroWithoutPdf_Throws()
    {
        var assets = CreateAssets();
        var runner = new FakeProcessRunner(_ => new ProcessResult(0, "", "", TimeSpan.Zero));

        var ex = await Should.ThrowAsync<LatexCompilationException>(() =>
            CreateCompiler(runner).CompileAsync(new LatexDocument("x", assets, LayoutOptions.Default), _root, TestContext.Current.CancellationToken));

        ex.Message.ShouldBe("Tectonic завершился успешно, но не создал cv.pdf.");
    }

    private string CreateAssets()
    {
        var assets = Directory.CreateDirectory(Path.Combine(_root.FullName, "assets"));
        File.WriteAllText(Path.Combine(assets.FullName, "resume.cls"), "cls");
        File.WriteAllText(Path.Combine(assets.FullName, "cv.tex.scriban"), "template");
        File.WriteAllText(Path.Combine(assets.FullName, "README.md"), "readme");
        Directory.CreateDirectory(Path.Combine(assets.FullName, "fonts"));
        File.WriteAllText(Path.Combine(assets.FullName, "fonts", "font.otf"), "font");
        return assets.FullName;
    }

    private static TectonicCompiler CreateCompiler(IProcessRunner runner, TectonicOptions? options = null) =>
        new(runner, Options.Create(options ?? new TectonicOptions()), NullLogger<TectonicCompiler>.Instance);
}
