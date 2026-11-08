// Ported from Resume Matcher v1.4.0, https://github.com/srbhr/Resume-Matcher
// (apps/backend/app/services/ats.py and the keyword functions of services/refiner.py).
// Copyright Resume Matcher contributors. Licensed under the Apache License, Version 2.0.
// Changes: rewritten in C#, recommendations and section visibility are left out.
// When updating: compare with upstream and regenerate backend/tests/CvAccelerator.Scoring.Tests/Golden.

using System.Text.RegularExpressions;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Scoring;

/// <summary>Score of one CV against vacancy keywords; deterministic.</summary>
public sealed record AtsBreakdown(
    double Overall,
    AtsSubScores SubScores,
    IReadOnlyList<string> MissingKeywords,
    IReadOnlyList<string> InjectableKeywords);

/// <summary>Resume Matcher's ATS score: same weights, matching rules and rounding.</summary>
public static partial class ResumeMatcherScorer
{
    private const double KeywordWeight = 0.40;
    private const double SkillsWeight = 0.20;
    private const double TitleWeight = 0.15;
    private const double SectionWeight = 0.15;
    private const double DateWeight = 0.10;

    private const double TitleInHeadline = 100.0;
    private const double TitleInSummary = 75.0;
    private const double TitleOverlapMax = 50.0;
    private const int MinDatesForConsistency = 2;
    private const int MaxListedKeywords = 10;

    // Han, Kana and Hangul, as UTF-16: supplementary ranges U+1B000–U+1B16F and U+20000–U+3FFFF are surrogate pairs.
    private const string CjkChar =
        @"(?:[ᄀ-ᇿ぀-ヿ㄰-㆏ㇰ-ㇿ㐀-鿿ꥠ-꥿가-퟿豈-﫿ｦ-ￜ]" +
        @"|\ud82c[\udc00-\udd6f]|[\ud840-\ud8bf][\udc00-\udfff])";

    private static readonly HashSet<string> TitleStopwords =
        new(["a", "an", "and", "the", "of", "for", "in", "to", "at", "&"], StringComparer.Ordinal);

    private static readonly string[][] SectionPatterns =
    [
        ["summary", "objective", "profile", "about"],
        ["experience", "work history", "employment"],
        ["education", "academic", "degree"],
        ["skills", "technologies", "competencies", "technical"],
    ];

    private static readonly string[] DateStyles = ["iso", "numeric", "name_year", "name_short_year", "year"];

    /// <param name="master">The source CV: tells keywords that can be added from it apart from truly missing ones.</param>
    public static AtsBreakdown Score(ScoringResume resume, JobKeywords keywords, ScoringResume master)
    {
        ArgumentNullException.ThrowIfNull(resume);
        ArgumentNullException.ThrowIfNull(keywords);
        ArgumentNullException.ThrowIfNull(master);

        var keywordMatch = Math.Clamp(CalculateKeywordMatch(resume, keywords), 0.0, 100.0);
        var (missing, injectable) = AnalyzeKeywordGaps(keywords, resume, master);
        var skills = SkillsCoverage(resume, keywords);
        var title = TitleMatch(resume, keywords);
        var sections = SectionCompleteness(resume);
        var dates = DateConsistency(resume);

        (double? Value, double Weight)[] components =
        [
            (keywordMatch, KeywordWeight),
            (skills, SkillsWeight),
            (title, TitleWeight),
            (sections, SectionWeight),
            (dates, DateWeight),
        ];
        var scored = components.Where(c => c.Value is not null).ToList();
        var totalWeight = scored.Sum(c => c.Weight);
        var overall = totalWeight > 0 ? scored.Sum(c => c.Value!.Value * c.Weight) / totalWeight : 0.0;

        return new AtsBreakdown(
            Round(overall),
            new AtsSubScores(Round(keywordMatch), Round(skills), Round(title), Round(sections), Round(dates)),
            [.. InPostingOrder(missing, keywords).Take(MaxListedKeywords)],
            [.. InPostingOrder(injectable, keywords).Take(MaxListedKeywords)]);
    }

    /// <summary>Share of the distinct vacancy terms found in the CV; 0 when the vacancy has no terms.</summary>
    public static double CalculateKeywordMatch(ScoringResume resume, JobKeywords keywords)
    {
        var text = RefinerText(resume).ToLowerInvariant();
        var terms = AllTerms(keywords).Distinct(StringComparer.Ordinal).ToList();
        return terms.Count == 0 ? 0.0 : terms.Count(t => RefinerKeywordInText(t, text)) * 100.0 / terms.Count;
    }

    /// <summary>Vacancy terms absent from the CV: those absent from the master too, and those the master has.</summary>
    public static (List<string> NonInjectable, List<string> Injectable) AnalyzeKeywordGaps(
        JobKeywords keywords, ScoringResume resume, ScoringResume master)
    {
        var tailoredText = RefinerText(resume).ToLowerInvariant();
        var masterText = RefinerText(master).ToLowerInvariant();

        var nonInjectable = new List<string>();
        var injectable = new List<string>();
        foreach (var keyword in AllTerms(keywords).Distinct(StringComparer.Ordinal))
        {
            if (RefinerKeywordInText(keyword, tailoredText))
                continue;
            (RefinerKeywordInText(keyword, masterText) ? injectable : nonInjectable).Add(keyword);
        }

        return (nonInjectable, injectable);
    }

    private static double SkillsCoverage(ScoringResume resume, JobKeywords keywords)
    {
        List<string> skills = [.. keywords.RequiredSkills ?? [], .. keywords.PreferredSkills ?? []];
        if (skills.Count == 0)
            return 0.0;

        var text = AllStrings(resume).ToLowerInvariant();
        var resumeSkills = resume.TechnicalSkills.Select(s => s.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        var matched = skills.Count(s => resumeSkills.Contains(s.ToLowerInvariant()) || AtsKeywordInText(s, text));
        return Math.Min(100.0, matched * 100.0 / skills.Count);
    }

    private static double? TitleMatch(ScoringResume resume, JobKeywords keywords)
    {
        if (string.IsNullOrWhiteSpace(keywords.Role))
            return null;

        if (AtsKeywordInText(keywords.Role, resume.Title.ToLowerInvariant()))
            return TitleInHeadline;
        if (AtsKeywordInText(keywords.Role, resume.Summary.ToLowerInvariant()))
            return TitleInSummary;

        var roleTokens = TitleTokens(keywords.Role);
        if (roleTokens.Count == 0)
            return 0.0;

        var overlap = (double)roleTokens.Intersect(TitleTokens(resume.Title), StringComparer.Ordinal).Count() / roleTokens.Count;
        return Round(overlap * TitleOverlapMax);
    }

    private static double SectionCompleteness(ScoringResume resume)
    {
        var hasContact = resume.Email.Length > 0 || resume.Phone.Length > 0;
        var sections = new[]
        {
            resume.Summary.Length > 0,
            resume.WorkExperience.Count > 0,
            resume.Education.Count > 0,
            resume.TechnicalSkills.Count > 0,
        }.Count(found => found);
        var contact = hasContact ? 1 : 0;
        if (sections > 0)
            return (sections + contact) * 100.0 / (SectionPatterns.Length + 1);

        // Unstructured data: section headings in the text.
        var text = AllStrings(resume).ToLowerInvariant();
        var headings = SectionPatterns.Count(patterns => patterns.Any(p => text.Contains(p, StringComparison.Ordinal)));
        return hasContact
            ? (headings + 1) * 100.0 / (SectionPatterns.Length + 1)
            : headings * 100.0 / SectionPatterns.Length;
    }

    private static double? DateConsistency(ScoringResume resume)
    {
        var values = resume.WorkExperience.Select(w => w.Years)
            .Concat(resume.Education.Select(e => e.Years))
            .Concat(resume.Projects.Select(p => p.Years));

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            foreach (Match match in DatePattern().Matches(value))
            {
                var style = DateStyles.First(s => match.Groups[s].Success);
                counts[style] = counts.GetValueOrDefault(style) + 1;
            }
        }

        var total = counts.Values.Sum();
        return total < MinDatesForConsistency ? null : Round(counts.Values.Max() * 100.0 / total);
    }

    private static IEnumerable<string> AllTerms(JobKeywords keywords) =>
        (keywords.RequiredSkills ?? []).Concat(keywords.PreferredSkills ?? []).Concat(keywords.Keywords ?? []);

    private static List<string> InPostingOrder(IEnumerable<string> keywords, JobKeywords job)
    {
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var keyword in AllTerms(job))
            rank.TryAdd(keyword.ToLowerInvariant(), rank.Count);

        return
        [
            .. keywords
                .OrderBy(k => rank.GetValueOrDefault(k.ToLowerInvariant(), rank.Count))
                .ThenBy(k => k.ToLowerInvariant(), StringComparer.Ordinal),
        ];
    }

    private static HashSet<string> TitleTokens(string text) =>
        TitleToken().Matches(text.ToLowerInvariant())
            .Select(m => m.Value)
            .Where(t => !TitleStopwords.Contains(t))
            .ToHashSet(StringComparer.Ordinal);

    /// <summary><c>ats.py</c>: whole-word match against already lowercased text.</summary>
    private static bool AtsKeywordInText(string keyword, string textLower)
    {
        var escaped = Regex.Escape(keyword.Trim().ToLowerInvariant());
        return escaped.Length > 0
            && Regex.IsMatch(textLower, $@"(?<!\w){escaped}(?!\w)", RegexOptions.CultureInvariant);
    }

    /// <summary><c>refiner.py</c>: a CJK keyword is a substring; CJK characters are also word boundaries for other terms.</summary>
    private static bool RefinerKeywordInText(string keyword, string text)
    {
        var normalized = keyword.Trim().ToLowerInvariant();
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

    /// <summary><c>ats._extract_all_text</c>: every string of the CV.</summary>
    private static string AllStrings(ScoringResume r) => string.Join(' ', Enumerable.Empty<string?>()
        .Concat([r.Name, r.Title, r.Email, r.Phone, r.Location, r.Summary])
        .Concat(r.WorkExperience.SelectMany(w => new[] { w.Title, w.Company, w.Location, w.Years }.Concat(w.Description)))
        .Concat(r.Education.SelectMany(e => new[] { e.Institution, e.Degree, e.Years, e.Description }))
        .Concat(r.Projects.SelectMany(p => new[] { p.Name, p.Role, p.Years }.Concat(p.Description)))
        .Concat(r.TechnicalSkills).Concat(r.Languages).Concat(r.Certifications).Concat(r.Awards));

    /// <summary><c>refiner._extract_all_text</c>: content sections only, without contacts and dates.</summary>
    private static string RefinerText(ScoringResume r) => string.Join(' ', Enumerable.Empty<string?>()
        .Append(r.Summary)
        .Concat(r.WorkExperience.SelectMany(w => new[] { w.Title, w.Company }.Concat(w.Description)))
        .Concat(r.Education.SelectMany(e => new[] { e.Degree, e.Institution, e.Description }))
        .Concat(r.Projects.SelectMany(p => new[] { p.Name, p.Role }.Concat(p.Description)))
        .Concat(r.TechnicalSkills).Concat(r.Certifications).Concat(r.Languages).Concat(r.Awards)
        .Where(p => !string.IsNullOrEmpty(p)));

    private static double Round(double value) => Math.Round(value, 1, MidpointRounding.ToEven);

    private static double? Round(double? value) => value is { } v ? Round(v) : null;

    [GeneratedRegex(CjkChar, RegexOptions.CultureInvariant)]
    private static partial Regex Cjk();

    [GeneratedRegex(@"[^\W_]+", RegexOptions.CultureInvariant)]
    private static partial Regex TitleToken();

    // Only English month names count: parsers do not recognise others, so those read as a bare year.
    [GeneratedRegex(
        @"(?<iso>\b(?:19|20)\d{2}[-/]\d{1,2}\b)" +
        @"|(?<numeric>\b\d{1,2}[/.-](?:19|20)\d{2}\b)" +
        @"|(?<name_year>\b(?i:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)\.?,?\s+(?:19|20)\d{2}\b)" +
        @"|(?<name_short_year>\b(?i:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)\.?\s+'\d{2}\b)" +
        @"|(?<year>\b(?:19|20)\d{2}\b)",
        RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();
}
