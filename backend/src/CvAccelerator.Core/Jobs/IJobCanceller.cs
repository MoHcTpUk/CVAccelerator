namespace CvAccelerator.Core.Jobs;

/// <summary>Stops a job the processor is running.</summary>
public interface IJobCanceller
{
    /// <summary>Cancels the job's pipeline; does nothing when the job is not running.</summary>
    void Cancel(JobId id);
}
