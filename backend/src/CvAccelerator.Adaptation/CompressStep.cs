using System.Globalization;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Scoring;

namespace CvAccelerator.Adaptation;

/// <summary>
/// After the adaptation: shortens a one-page CV that is longer than the limit of visible characters
/// (<see cref="CvCompressor"/>). A CV within the limit, or a job without the page limit, passes unchanged without an LLM
/// call, as does any CV when compression is off (<see cref="Core.Jobs.AdaptationRequest.Compress"/>; the step is then
/// hidden from the job's steps). Never fails the job except on cancellation: a CV still too long goes on with a warning in the step's progress,
/// and the PDF layout fit stays the last resort. With the user's skill choice, the result is checked against it
/// (<see cref="SkillSelectionGuard"/>).
/// </summary>
public sealed class CompressStep(CvCompressor compressor) : IPipelineStep
{
    public const string StepName = "compress";

    public const string NoLimitMessage = "Лимит страницы выключен: сжатие не требуется";

    public const string DisabledMessage = "Сжатие выключено";

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [ArtifactKeys.AdaptedCv];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.AdaptedCv, ArtifactKeys.SkillViolations];

    public static string WithinLimitMessage(int length, int limit) =>
        string.Create(CultureInfo.InvariantCulture, $"Длина {length} / {limit}, сжатие не требуется");

    public async Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The extracted terms, if any: the required (or the selected) ones must survive the compression.
        context.Artifacts.TryGet(ArtifactKeys.JobKeywords, out var keywords);
        context.Artifacts.TryGet(ArtifactKeys.SkillSelection, out var selection);
        var result = await compressor.CompressAsync(
            context.Request,
            context.Artifacts.Get(ArtifactKeys.AdaptedCv),
            keywords,
            selection,
            context.WorkDir,
            context.JobId.ToString(),
            new StepMessageProgress(context.Progress),
            cancellationToken).ConfigureAwait(false);

        var cv = result.Cv;
        var report = selection is null ? null : CvAdaptationStep.CheckSkills(context, ref cv, selection);
        context.Artifacts.Set(ArtifactKeys.AdaptedCv, cv);
        context.Progress.Report(new StepProgress(
            StepName, StepState.Running, context.Request.Compress ? Message(result) : DisabledMessage, Summary: CvAdaptationStep.JoinReports(result.Summary, report)));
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
