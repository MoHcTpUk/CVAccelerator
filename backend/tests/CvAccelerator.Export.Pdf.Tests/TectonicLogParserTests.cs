namespace CvAccelerator.Export.Pdf.Tests;

/// <summary>Fixtures are real Tectonic 0.17 outputs (<c>tectonic -X compile x.tex --keep-logs --untrusted</c>).</summary>
public sealed class TectonicLogParserTests
{
    [Fact]
    public void UndefinedControlSequence_MessageHasTextAndLine()
    {
        var failure = Parse("undef");

        failure.Message.ShouldBe("Ошибка компиляции LaTeX: Undefined control sequence (строка 4)");
        failure.Details.ShouldContain("! Undefined control sequence.");
        failure.Details.ShouldContain(@"l.4 \undefinedmacro");
        failure.Details.ShouldContain(@">    4: \undefinedmacro");
        failure.Details.ShouldContain("stderr (last");
    }

    [Fact]
    public void MissingDollar_LineReferenceAfterInsertedText()
    {
        var failure = Parse("dollar");

        failure.Message.ShouldBe("Ошибка компиляции LaTeX: Missing $ inserted (строка 3)");
        failure.Details.ShouldContain(">    3: Price is a_b here");
    }

    [Fact]
    public void MissingFile_DoubleExclamationIsCleaned()
    {
        var failure = Parse("missing");

        failure.Message.ShouldBe("Ошибка компиляции LaTeX: LaTeX Error: File `nonexistentpkgxyz.sty' not found (строка 3)");
    }

    [Fact]
    public void LogExcerpt_IsLimitedToFiveLinesAroundError()
    {
        var log = string.Join('\n', Enumerable.Range(1, 40).Select(i => $"line {i}"))
            + "\n! Undefined control sequence.\nl.7 \\foo\n" + string.Join('\n', Enumerable.Range(43, 20).Select(i => $"line {i}"));

        var failure = TectonicLogParser.Parse(log, "", null);

        failure.Details.ShouldContain("cv.log (lines 36-47):");
        failure.Details.ShouldContain("line 36");
        failure.Details.ShouldNotContain("line 35\n");
        failure.Details.ShouldContain("line 47");
        failure.Details.ShouldNotContain("line 48");
    }

    [Fact]
    public void ErrorWithoutLineReference_MessageHasNoLine()
    {
        var failure = TectonicLogParser.Parse("! Emergency stop.\n<*> cv.tex\n", "", null);

        failure.Message.ShouldBe("Ошибка компиляции LaTeX: Emergency stop");
    }

    [Fact]
    public void NoLog_UsesStderrErrorLines()
    {
        var stderr = Read("undef.stderr.txt");

        var failure = TectonicLogParser.Parse(null, stderr, Read("undef.tex"));

        failure.Message.ShouldBe("Ошибка компиляции LaTeX: undef.tex:4: Undefined control sequence");
        failure.Details.ShouldContain("cv.log: not written.");
        failure.Details.ShouldContain("error: the XeTeX engine had an unrecoverable error");
        failure.Details.ShouldContain(@">    4: \undefinedmacro");
    }

    [Fact]
    public void NoLogNoErrorLines_GenericMessage()
    {
        var failure = TectonicLogParser.Parse(null, "something odd\n", null);

        failure.Message.ShouldBe("Ошибка компиляции LaTeX: Tectonic завершился с ошибкой.");
        failure.Details.ShouldContain("something odd");
    }

    [Fact]
    public void NetworkError_GivesCacheHint()
    {
        var failure = TectonicLogParser.Parse(null, Read("network.stderr.txt"), null);

        failure.Message.ShouldBe(TectonicLogParser.NetworkErrorMessage);
        failure.Details.ShouldContain("this bundle isn't cached, and we couldn't get it from the internet");
    }

    [Fact]
    public void RelayHostInStderr_GivesCacheHint()
    {
        var failure = TectonicLogParser.Parse(null, "error: failed to fetch https://relay.fullyjustified.net/default_bundle_v33.tar\n", null);

        failure.Message.ShouldBe(TectonicLogParser.NetworkErrorMessage);
    }

    [Fact]
    public void Stderr_OnlyLastThirtyLinesInDetails()
    {
        var stderr = string.Join('\n', Enumerable.Range(1, 50).Select(i => $"err {i}"));

        var failure = TectonicLogParser.Parse(null, stderr, null);

        failure.Details.ShouldContain("stderr (last 30 lines):");
        failure.Details.ShouldContain("err 21\n");
        failure.Details.ShouldNotContain("err 20\n");
        failure.Details.ShouldEndWith("err 50");
    }

    private static CompilationFailure Parse(string name) =>
        TectonicLogParser.Parse(Read($"{name}.log"), Read($"{name}.stderr.txt"), Read($"{name}.tex"));

    private static string Read(string name) => File.ReadAllText(TestPaths.OutputFile("Fixtures", name));
}
