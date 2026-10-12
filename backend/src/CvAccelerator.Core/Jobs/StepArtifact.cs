namespace CvAccelerator.Core.Jobs;

/// <summary>File a pipeline step produced, downloadable from the step's tab.</summary>
public sealed record StepArtifact(string FileName, string ContentType, byte[] Content);
