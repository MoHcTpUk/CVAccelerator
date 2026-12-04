// The matching rules are ported from Resume Matcher v1.4.0, https://github.com/srbhr/Resume-Matcher
// (apps/backend/app/services/ats.py and services/refiner.py). Licensed under the Apache License, Version 2.0.

using System.Text.RegularExpressions;

namespace CvAccelerator.Core.Scoring;

/// <summary>
/// Whether a vacancy term is in a text: as a whole word, case-insensitively. The ATS score and the skill selection
/// check use the same rules, so "the skill is in the CV" means the same to both.
/// </summary>
public static partial class TermMatcher
{
    // Han, Kana and Hangul, as UTF-16: supplementary ranges U+1B000–U+1B16F and U+20000–U+3FFFF are surrogate pairs.
    private const string CjkChar =
        @"(?:[ᄀ-ᇿ぀-ヿ㄰-㆏ㇰ-ㇿ㐀-鿿ꥠ-꥿가-퟿豈-﫿ｦ-ￜ]" +
        @"|\ud82c[\udc00-\udd6f]|[\ud840-\ud8bf][\udc00-\udfff])";

    /// <summary>
    /// <c>refiner.py</c>: a whole-word match; a CJK term is a substring, and CJK characters are also word boundaries
    /// for other terms. "Java" is not found in "JavaScript".
    /// </summary>
    public static bool Contains(string text, string term)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(term);

        var normalized = term.Trim().ToLowerInvariant();
        if (normalized.Length == 0)
            return false;

        var textLower = text.ToLowerInvariant();
        if (Cjk().IsMatch(normalized))
            return textLower.Contains(normalized, StringComparison.Ordinal);

        var escaped = Regex.Escape(normalized);
        return Regex.IsMatch(
            textLower,
            $@"(?:(?<!\w)|(?<={CjkChar})){escaped}(?:(?!\w)|(?={CjkChar}))",
            RegexOptions.CultureInvariant);
    }

    /// <summary><c>ats.py</c>: a whole-word match without the CJK rules.</summary>
    public static bool ContainsWord(string text, string term)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(term);

        var escaped = Regex.Escape(term.Trim().ToLowerInvariant());
        return escaped.Length > 0
            && Regex.IsMatch(text.ToLowerInvariant(), $@"(?<!\w){escaped}(?!\w)", RegexOptions.CultureInvariant);
    }

    [GeneratedRegex(CjkChar, RegexOptions.CultureInvariant)]
    private static partial Regex Cjk();
}
