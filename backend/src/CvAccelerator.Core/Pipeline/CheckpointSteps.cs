namespace CvAccelerator.Core.Pipeline;

/// <summary>Names of the checkpoint steps the job processor treats differently on pause and resume.</summary>
public static class CheckpointSteps
{
    /// <summary>Pause for the user's choice of vacancy skills; the job resumes without a CV of the user's.</summary>
    public const string ExtractKeywords = "extract-keywords";

    /// <summary>Pause for the user's review of the CV; the job resumes with the approved CV.</summary>
    public const string Review = "review";
}
