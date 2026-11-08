namespace CvAccelerator.Core.Scoring;

/// <summary>Components of the score, 0–100; <c>null</c> — the component cannot be evaluated and its weight is redistributed.</summary>
public sealed record AtsSubScores(
    double KeywordMatch,
    double SkillsCoverage,
    double? TitleMatch,
    double SectionCompleteness,
    double? DateConsistency);

/// <summary>Match of the final CV with the vacancy. It measures literal keyword overlap, not truthfulness.</summary>
/// <param name="Overall">Score of the final CV, 0–100.</param>
/// <param name="BaseOverall">Score of the base CV against the same vacancy keywords.</param>
/// <param name="MissingKeywords">Vacancy keywords found neither in the final CV nor in the base CV.</param>
/// <param name="InjectableKeywords">Vacancy keywords absent from the final CV but present in the base CV.</param>
public sealed record AtsScoreResult(
    double Overall,
    double BaseOverall,
    AtsSubScores SubScores,
    IReadOnlyList<string> MissingKeywords,
    IReadOnlyList<string> InjectableKeywords);
