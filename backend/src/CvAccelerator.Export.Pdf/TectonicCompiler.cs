using System.Globalization;
using System.Text;
using CvAccelerator.Core.IO;
using CvAccelerator.Core.Processes;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Export.Pdf;

/// <summary>Compiles LaTeX with <c>tectonic -X compile</c>.</summary>
public sealed partial class TectonicCompiler : ILatexCompiler
{
    public const string SourceFileName = "cv.tex";
    public const string PdfFileName = "cv.pdf";
    public const string LogFileName = "cv.log";
    public const string CacheDirectoryVariable = "TECTONIC_CACHE_DIR";

    public const string OnlyCachedHint =
        "Кэш пакетов Tectonic пуст или неполон, а загрузка запрещена (Latex:Tectonic:OnlyCached): прогрейте кэш — " +
        "запустите приложение один раз с OnlyCached=false и доступом в сеть.";

    private static readonly string[] ExcludedAssetExtensions = [".scriban", ".md"];
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly IProcessRunner _processRunner;
    private readonly TectonicOptions _options;
    private readonly string? _cacheDirectory;
    private readonly ILogger<TectonicCompiler> _logger;

    public TectonicCompiler(IProcessRunner processRunner, IOptions<TectonicOptions> options, ILogger<TectonicCompiler> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _processRunner = processRunner;
        _options = options.Value;
        _cacheDirectory = string.IsNullOrWhiteSpace(_options.CacheDirectory) ? null : PathResolver.Resolve(_options.CacheDirectory);
        _logger = logger;
    }

    public async Task<byte[]> CompileAsync(LatexDocument document, DirectoryInfo outputDirectory, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(outputDirectory);

        outputDirectory.Create();
        var directory = outputDirectory.FullName;

        CopyAssets(document.AssetsDirectory, directory);
        var pdfPath = Path.Combine(directory, PdfFileName);
        var logPath = Path.Combine(directory, LogFileName);
        File.Delete(pdfPath);
        File.Delete(logPath);
        await File.WriteAllTextAsync(Path.Combine(directory, SourceFileName), document.Source, Utf8NoBom, ct).ConfigureAwait(false);

        var spec = CreateSpec(directory);

        ProcessResult result;
        try
        {
            result = await _processRunner.RunAsync(spec, ct).ConfigureAwait(false);
        }
        catch (ProcessStartException ex)
        {
            throw new LatexCompilationException(
                $"Tectonic не найден: '{_options.ExecutablePath}'. Проверьте Latex:Tectonic:ExecutablePath.",
                ex.Message,
                ex);
        }
        catch (ProcessTimeoutException ex)
        {
            throw new LatexCompilationException(
                string.Create(CultureInfo.InvariantCulture, $"Компиляция LaTeX не уложилась в {_options.CompileTimeout.TotalSeconds:0.#} с"),
                ex.PartialStandardError,
                ex);
        }

        if (result.ExitCode != 0)
        {
            var log = File.Exists(logPath) ? await File.ReadAllTextAsync(logPath, ct).ConfigureAwait(false) : null;
            var failure = TectonicLogParser.Parse(log, result.StandardError, document.Source);
            // No cv.log with --only-cached: TeX did not even start because the package cache lacks the format/files.
            var message = _options.OnlyCached && log is null ? $"{OnlyCachedHint} {failure.Message}" : failure.Message;
            LogFailed(result.ExitCode, message);
            throw new LatexCompilationException(message, failure.Details);
        }

        if (!File.Exists(pdfPath))
        {
            throw new LatexCompilationException(
                "Tectonic завершился успешно, но не создал cv.pdf.",
                result.StandardError);
        }

        var pdf = await File.ReadAllBytesAsync(pdfPath, ct).ConfigureAwait(false);
        LogCompiled(pdf.Length, (long)result.Duration.TotalMilliseconds);
        return pdf;
    }

    internal ProcessSpec CreateSpec(string directory)
    {
        List<string> arguments = ["-X", "compile", SourceFileName, "--outdir", directory, "--keep-logs", "--untrusted"];
        if (_options.OnlyCached)
            arguments.Add("--only-cached");

        return new ProcessSpec
        {
            FileName = _options.ExecutablePath,
            Arguments = arguments,
            WorkingDirectory = directory,
            Timeout = _options.CompileTimeout,
            Environment = _cacheDirectory is null
                ? null
                : new Dictionary<string, string?> { [CacheDirectoryVariable] = _cacheDirectory },
        };
    }

    private static void CopyAssets(string assetsDirectory, string targetDirectory)
    {
        if (!Directory.Exists(assetsDirectory))
        {
            throw new LatexCompilationException(
                $"Папка ресурсов шаблона LaTeX не найдена: {assetsDirectory}");
        }

        foreach (var file in Directory.EnumerateFiles(assetsDirectory, "*", SearchOption.AllDirectories))
        {
            if (ExcludedAssetExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                continue;

            var target = Path.Combine(targetDirectory, Path.GetRelativePath(assetsDirectory, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Tectonic produced {PdfBytes} bytes in {ElapsedMs} ms")]
    private partial void LogCompiled(int pdfBytes, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tectonic exited with code {ExitCode}: {Error}")]
    private partial void LogFailed(int exitCode, string error);
}
