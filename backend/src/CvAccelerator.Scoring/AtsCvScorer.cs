using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Scoring;
using Microsoft.Extensions.Logging;

namespace CvAccelerator.Scoring;

/// <summary>Scores the CV and the base CV against the same vacancy keywords.</summary>
public sealed partial class AtsCvScorer(ILogger<AtsCvScorer> logger) : ICvScorer
{
    public AtsScoreResult? TryScore(CvDocument baseCv, CvDocument cv, JobKeywords? keywords)
    {
        ArgumentNullException.ThrowIfNull(baseCv);
        ArgumentNullException.ThrowIfNull(cv);

        if (keywords is null)
            return null;

        try
        {
            var master = ScoringResume.From(baseCv);
            var final = ResumeMatcherScorer.Score(ScoringResume.From(cv), keywords, master);
            var baseScore = ResumeMatcherScorer.Score(master, keywords, master);
            LogScored(baseScore.Overall, final.Overall);
            return new AtsScoreResult(final.Overall, baseScore.Overall, final.SubScores, final.MissingKeywords, final.InjectableKeywords);
        }
        catch (Exception ex)
        {
            LogNotCalculated(ex);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "ATS score: base CV {BaseScore}, final CV {FinalScore}")]
    private partial void LogScored(double baseScore, double finalScore);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ATS score not calculated; the job goes on without it")]
    private partial void LogNotCalculated(Exception exception);
}
