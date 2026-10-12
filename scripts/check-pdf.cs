#!/usr/bin/env dotnet
#:package PdfPig@0.1.16

// PDF check utility for CV Accelerator.
// Usage: dotnet run scripts/check-pdf.cs -- <file.pdf> [--expect-pages N] [--expect-a4] [--contains "<text>"]...
// Prints page count, page size, Title/Author/Keywords, fonts and the extracted text (ContentOrderTextExtractor).
// Exit code: 0 — all expectations met, 1 — an expectation failed, 2 — usage or read error.

using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

const double A4Width = 595;
const double A4Height = 842;
const double A4Tolerance = 1;

string? path = null;
int? expectPages = null;
var expectA4 = false;
var contains = new List<string>();

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--expect-pages" when i + 1 < args.Length && int.TryParse(args[i + 1], out var pages):
            expectPages = pages;
            i++;
            break;
        case "--expect-a4":
            expectA4 = true;
            break;
        case "--contains" when i + 1 < args.Length:
            contains.Add(args[++i]);
            break;
        case var arg when !arg.StartsWith("--", StringComparison.Ordinal) && path is null:
            path = arg;
            break;
        default:
            return Usage($"Unknown or incomplete option: {args[i]}");
    }
}

if (path is null)
    return Usage("PDF file is not specified.");

if (!File.Exists(path))
{
    Console.Error.WriteLine($"File not found: {path}");
    return 2;
}

var failures = new List<string>();

try
{
    using var document = PdfDocument.Open(path);
    var info = document.Information;

    Console.WriteLine($"File:     {Path.GetFullPath(path)}");
    Console.WriteLine($"Pages:    {document.NumberOfPages}");
    Console.WriteLine($"Title:    {info.Title}");
    Console.WriteLine($"Author:   {info.Author}");
    Console.WriteLine($"Subject:  {info.Subject}");
    Console.WriteLine($"Keywords: {info.Keywords}");

    var fonts = new SortedSet<string>(StringComparer.Ordinal);
    var text = new List<string>();

    foreach (var page in document.GetPages())
    {
        Console.WriteLine($"Page {page.Number}:   {page.Width:0.##} x {page.Height:0.##} pt");

        if (expectA4 && (Math.Abs(page.Width - A4Width) > A4Tolerance || Math.Abs(page.Height - A4Height) > A4Tolerance))
            failures.Add($"page {page.Number} is {page.Width:0.##} x {page.Height:0.##} pt, expected A4 ({A4Width} x {A4Height} ± {A4Tolerance})");

        foreach (var letter in page.Letters)
            fonts.Add(letter.FontName ?? "<unknown>");

        text.Add(ContentOrderTextExtractor.GetText(page));
    }

    Console.WriteLine($"Fonts:    {string.Join(", ", fonts)}");
    Console.WriteLine();
    Console.WriteLine("----- text -----");
    foreach (var pageText in text)
        Console.WriteLine(pageText);
    Console.WriteLine("----------------");
    Console.WriteLine();

    if (expectPages is { } expected && document.NumberOfPages != expected)
        failures.Add($"page count is {document.NumberOfPages}, expected {expected}");

    var normalizedText = CollapseWhitespace(string.Join(" ", text));
    foreach (var needle in contains)
    {
        if (!normalizedText.Contains(CollapseWhitespace(needle), StringComparison.Ordinal))
            failures.Add($"text does not contain \"{needle}\"");
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Cannot read PDF: {ex.Message}");
    return 2;
}

if (failures.Count == 0)
{
    Console.WriteLine("OK: all expectations met");
    return 0;
}

foreach (var failure in failures)
    Console.Error.WriteLine($"FAIL: {failure}");

return 1;

static string CollapseWhitespace(string value) => Regex.Replace(value, @"\s+", " ").Trim();

static int Usage(string error)
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine("Usage: dotnet run scripts/check-pdf.cs -- <file.pdf> [--expect-pages N] [--expect-a4] [--contains \"<text>\"]...");
    return 2;
}
