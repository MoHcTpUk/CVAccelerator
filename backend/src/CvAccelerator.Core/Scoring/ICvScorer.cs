using CvAccelerator.Core.Cv;

namespace CvAccelerator.Core.Scoring;

/// <summary>Scores a CV against the vacancy keywords. Deterministic and cheap: no LLM involved.</summary>
public interface ICvScorer
{
    /// <summary>The score is optional: never throws, <c>null</c> when there are no keywords or the CV cannot be scored.</summary>
    AtsScoreResult? TryScore(CvDocument baseCv, CvDocument cv, JobKeywords? keywords);
}
