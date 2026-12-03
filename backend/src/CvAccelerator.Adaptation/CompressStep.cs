using System.Globalization;
using CvAccelerator.Core.Pipeline;

namespace CvAccelerator.Adaptation;

/// <summary>
/// After the adaptation: shortens a one-page CV that is longer than the limit of visible characters
/// (<see cref="CvCompressor"/>). A CV within the limit, or a job without the page limit, passes unchanged without an LLM
/// call. Never fails the job except on cancellation: a CV still too long goes on with a warning in the step's progress,
/// and the PDF layout fit stays the last resort.
/// </summary>
public sealed class CompressStep(CvCompressor compressor) : IPipelineStep
{
    public const string StepName = "compress";

    public const string NoLimitMessage = "Лимит страницы выключен: сжатие не требуется";

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [ArtifactKeys.AdaptedCv];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.AdaptedCv];

    public static string WithinLimitMessage(int length, int limit) =>
        string.Create(CultureInfo.InvariantCulture, $"Длина {length} / {limit}, сжатие не требуется");

    public async Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The terms "adapt" extracted, if it did: the required ones must survive the compression.
        context.Artifacts.TryGet(ArtifactKeys.JobKeywords, out var keywords);
        var result = await compressor.CompressAsync(
            context.Request,
            context.Artifacts.Get(ArtifactKeys.AdaptedCv),
            keywords,
            context.WorkDir,
            context.JobId.ToString(),
            new StepMessageProgress(context.Progress),
            cancellationToken).ConfigureAwait(false);

        context.Artifacts.Set(ArtifactKeys.AdaptedCv, result.Cv);
        context.Progress.Report(new StepProgress(StepName, StepState.Running, Message(result), Summary: result.Summary));
    }

    private static string Message(CvCompression result) => result switch
    {
        { Limit: null } => NoLimitMessage,
        { Attempts: 0, Limit: { } limit } => WithinLimitMessage(result.LengthAfter, limit),
        { LimitMet: false, Limit: { } limit } => CvCompressor.LimitExceededWarning(result.LengthAfter, limit),
        { Limit: { } limit } => string.Create(
            CultureInfo.InvariantCulture, $"Сжато: {result.LengthBefore} → {result.LengthAfter} / {limit}"),
    };

    /// <summary>Forwards compressor and LLM client statuses as <see cref="StepState.Running"/> progress of this step.</summary>
    private sealed class StepMessageProgress(IProgress<StepProgress> progress) : IProgress<string>
    {
        public void Report(string value) => progress.Report(new StepProgress(StepName, StepState.Running, value));
    }
}
