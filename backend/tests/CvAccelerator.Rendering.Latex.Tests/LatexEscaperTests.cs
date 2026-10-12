namespace CvAccelerator.Rendering.Latex.Tests;

public sealed class LatexEscaperTests
{
    [Theory]
    [InlineData(@"\", @"\textbackslash{}")]
    [InlineData("{", @"\{")]
    [InlineData("}", @"\}")]
    [InlineData("&", @"\&")]
    [InlineData("%", @"\%")]
    [InlineData("$", @"\$")]
    [InlineData("#", @"\#")]
    [InlineData("_", @"\_")]
    [InlineData("~", @"\textasciitilde{}")]
    [InlineData("^", @"\textasciicircum{}")]
    [InlineData("<>|\"", "<>|\"")]
    [InlineData("a-b", "a-b")]
    public void EscapeText_EscapesEachSpecialCharacter(string input, string expected)
    {
        LatexEscaper.EscapeText(input).ShouldBe(expected);
    }

    [Fact]
    public void EscapeText_MixedString_ExactResult()
    {
        LatexEscaper.EscapeText(@"50% of $100 & #1_{x}^~\")
            .ShouldBe(@"50\% of \$100 \& \#1\_\{x\}\textasciicircum{}\textasciitilde{}\textbackslash{}");
    }

    [Fact]
    public void EscapeText_DoesNotEscapeTwice()
    {
        LatexEscaper.EscapeText(@"\textbackslash{}").ShouldBe(@"\textbackslash{}textbackslash\{\}");
        LatexEscaper.EscapeText(@"\\").ShouldBe(@"\textbackslash{}\textbackslash{}");
    }

    [Theory]
    [InlineData("2013--2017", "2013-{}-2017")]
    [InlineData("a --- b", "a -{}-{}- b")]
    [InlineData("----", "-{}-{}-{}-")]
    public void EscapeText_BreaksDashLigatures(string input, string expected)
    {
        LatexEscaper.EscapeText(input).ShouldBe(expected);
    }

    [Theory]
    [InlineData("line1\nline2", "line1 line2")]
    [InlineData("a\r\n\r\nb", "a b")]
    [InlineData("a\tb", "a b")]
    [InlineData("  a   b  ", "a b")]
    [InlineData("\n\ta\u00A0\u2003b\n", "a b")]
    public void EscapeText_NormalizesWhitespace(string input, string expected)
    {
        LatexEscaper.EscapeText(input).ShouldBe(expected);
    }

    [Theory]
    [InlineData("a\u0000b", "ab")]
    [InlineData("a\u0007b\u001Bc\u007F", "abc")]
    [InlineData("a\u0085b", "a b")] // NEL is whitespace
    public void EscapeText_RemovesControlCharacters(string input, string expected)
    {
        LatexEscaper.EscapeText(input).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Chișinău")]
    [InlineData("résumé")]
    [InlineData("a — b")]
    [InlineData("Русский, 中文")]
    public void EscapeText_KeepsUnicode(string input)
    {
        LatexEscaper.EscapeText(input).ShouldBe(input);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\t ")]
    public void EscapeText_NullOrEmpty_ReturnsEmpty(string? input)
    {
        LatexEscaper.EscapeText(input).ShouldBe("");
    }

    [Fact]
    public void EscapeUrl_PlanExample()
    {
        LatexEscaper.EscapeUrl("https://example.com/a_b/c~d?x=1&y=2#frag%20")
            .ShouldBe(@"https://example.com/a\_b/c\~d?x=1\&y=2\#frag\%20");
    }

    [Fact]
    public void EscapeUrl_KeepsSafeCharacters()
    {
        const string url = "https://user@host.io:8080/p-a.t_h/x?q=a+b;c=(d),e*f!g'h";
        LatexEscaper.EscapeUrl(url).ShouldBe(url.Replace("_", @"\_"));
    }

    [Fact]
    public void EscapeUrl_Space_IsPercentEncoded()
    {
        LatexEscaper.EscapeUrl("https://a.io/my file").ShouldBe(@"https://a.io/my\%20file");
    }

    [Theory]
    [InlineData("{", @"\%7B")]
    [InlineData("}", @"\%7D")]
    [InlineData(@"\", @"\%5C")]
    [InlineData("^", @"\%5E")]
    [InlineData("$", @"\%24")]
    [InlineData("\"", @"\%22")]
    public void EscapeUrl_LatexSpecials_ArePercentEncoded(string input, string expected)
    {
        LatexEscaper.EscapeUrl("https://a.io/" + input).ShouldBe("https://a.io/" + expected);
    }

    [Fact]
    public void EscapeUrl_NonAscii_IsPercentEncodedAsUtf8()
    {
        LatexEscaper.EscapeUrl("https://a.io/ș/é/😀")
            .ShouldBe(@"https://a.io/\%C8\%99/\%C3\%A9/\%F0\%9F\%98\%80");
    }

    [Theory]
    [InlineData("https://www.linkedin.com/in/x/", "linkedin.com/in/x")]
    [InlineData("https://www.linkedin.com/in/shmatkov-oleg-199bab205", "linkedin.com/in/shmatkov-oleg-199bab205")]
    [InlineData("http://github.com/user_name", @"github.com/user\_name")]
    [InlineData("example.com/", "example.com")]
    public void UrlDisplayText_StripsSchemeWwwAndTrailingSlash(string url, string expected)
    {
        LatexEscaper.UrlDisplayText(url).ShouldBe(expected);
    }
}
