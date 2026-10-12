using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CvAccelerator.Export.Pdf;

/// <summary>User-facing message and diagnostics extracted from a failed Tectonic run.</summary>
public sealed record CompilationFailure(string Message, string Details);

/// <summary>Builds <see cref="CompilationFailure"/> from cv.log, Tectonic stderr and the compiled source.</summary>
public static partial class TectonicLogParser
{
    public const string NetworkErrorMessage =
        "Tectonic не смог скачать пакеты LaTeX (нет сети?). Прогрейте кэш или включите Latex:Tectonic:OnlyCached " +
        "с заранее прогретым кэшем.";

    private const int LogContextLines = 5;
    private const int SourceContextLines = 2;
    private const int StderrTailLines = 30;
    private const int MaxErrorToLineDistance = 20;

    private static readonly string[] NetworkMarkers = ["couldn't get it from the internet", "relay.fullyjustified.net"];

    /// <param name="log">Contents of cv.log, or <c>null</c> when Tectonic did not write it.</param>
    /// <param name="stderr">Tectonic standard error.</param>
    /// <param name="source">Compiled cv.tex, to quote the offending lines.</param>
    public static CompilationFailure Parse(string? log, string stderr, string? source)
    {
        var logLines = SplitLines(log);
        var stderrLines = SplitLines(stderr);
        var details = new StringBuilder();

        string message;
        int? sourceLine = null;

        var errorIndex = Array.FindIndex(logLines, l => l.StartsWith("! ", StringComparison.Ordinal));
        if (errorIndex >= 0)
        {
            var lineIndex = FindLineReference(logLines, errorIndex, out var lineNumber);
            sourceLine = lineNumber;

            var text = CleanErrorText(logLines[errorIndex]);
            message = lineNumber is { } n
                ? string.Create(CultureInfo.InvariantCulture, $"Ошибка компиляции LaTeX: {text} (строка {n})")
                : $"Ошибка компиляции LaTeX: {text}";

            var from = Math.Max(0, errorIndex - LogContextLines);
            var to = Math.Min(logLines.Length - 1, (lineIndex ?? errorIndex) + LogContextLines);
            details.AppendLine(CultureInfo.InvariantCulture, $"cv.log (lines {from + 1}-{to + 1}):");
            for (var i = from; i <= to; i++)
                details.AppendLine(logLines[i]);
        }
        else
        {
            var errors = stderrLines
                .Where(l => l.StartsWith("error:", StringComparison.Ordinal))
                .Select(l => l["error:".Length..].Trim())
                .Where(l => l.Length > 0)
                .ToList();

            message = errors.Count > 0
                ? $"Ошибка компиляции LaTeX: {errors[0]}"
                : "Ошибка компиляции LaTeX: Tectonic завершился с ошибкой.";

            sourceLine = errors.Count > 0 ? FindStderrLineReference(errors[0]) : null;
            details.AppendLine(log is null ? "cv.log: not written." : "cv.log: no error lines found.");
        }

        if (NetworkMarkers.Any(m => stderr.Contains(m, StringComparison.OrdinalIgnoreCase)))
            message = NetworkErrorMessage;

        if (stderrLines.Length > 0)
        {
            var tail = stderrLines.TakeLast(StderrTailLines).ToList();
            details.AppendLine();
            details.AppendLine(CultureInfo.InvariantCulture, $"stderr (last {tail.Count} lines):");
            foreach (var line in tail)
                details.AppendLine(line);
        }

        if (sourceLine is { } number && source is not null)
            AppendSourceExcerpt(details, SplitLines(source), number);

        return new CompilationFailure(message, details.ToString().TrimEnd());
    }

    private static int? FindLineReference(string[] logLines, int errorIndex, out int? lineNumber)
    {
        var last = Math.Min(logLines.Length - 1, errorIndex + MaxErrorToLineDistance);
        for (var i = errorIndex + 1; i <= last; i++)
        {
            if (i > errorIndex + 1 && logLines[i].StartsWith("! ", StringComparison.Ordinal))
                break;

            var match = LogLineReference().Match(logLines[i]);
            if (match.Success)
            {
                lineNumber = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                return i;
            }
        }

        lineNumber = null;
        return null;
    }

    private static int? FindStderrLineReference(string error)
    {
        var match = StderrLineReference().Match(error);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>"! ! LaTeX Error: File `x.sty' not found.." → "LaTeX Error: File `x.sty' not found".</summary>
    private static string CleanErrorText(string line)
    {
        var text = line.AsSpan().Trim();
        while (text.StartsWith("!"))
            text = text[1..].TrimStart();

        return text.TrimEnd('.').ToString();
    }

    private static void AppendSourceExcerpt(StringBuilder details, string[] sourceLines, int lineNumber)
    {
        if (lineNumber < 1 || lineNumber > sourceLines.Length)
            return;

        var from = Math.Max(1, lineNumber - SourceContextLines);
        var to = Math.Min(sourceLines.Length, lineNumber + SourceContextLines);

        details.AppendLine();
        details.AppendLine(CultureInfo.InvariantCulture, $"cv.tex (lines {from}-{to}):");
        for (var n = from; n <= to; n++)
            details.AppendLine(CultureInfo.InvariantCulture, $"{(n == lineNumber ? ">" : " ")}{n,5}: {sourceLines[n - 1]}");
    }

    private static string[] SplitLines(string? text) =>
        string.IsNullOrEmpty(text)
            ? []
            : text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

    [GeneratedRegex(@"^l\.(\d+)(?:\s|$)")]
    private static partial Regex LogLineReference();

    /// <summary>"cv.tex:4: Undefined control sequence".</summary>
    [GeneratedRegex(@"^[^:\s]+\.tex:(\d+):")]
    private static partial Regex StderrLineReference();
}
