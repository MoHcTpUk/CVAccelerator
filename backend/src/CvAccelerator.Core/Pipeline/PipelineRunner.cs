using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Core.Pipeline;

/// <summary>Runs the configured steps sequentially. No retries: the first error stops the pipeline.</summary>
public sealed partial class PipelineRunner : IPipelineRunner
{
    private readonly IReadOnlyList<IPipelineStep> _registeredSteps;
    private readonly PipelineOptions _options;
    private readonly ILogger<PipelineRunner> _logger;
    private readonly Lazy<IReadOnlyList<IPipelineStep>> _orderedSteps;

    public PipelineRunner(
        IEnumerable<IPipelineStep> steps,
        IOptions<PipelineOptions> options,
        ILogger<PipelineRunner> logger)
    {
        _registeredSteps = [.. steps];
        _options = options.Value;
        _logger = logger;
        _orderedSteps = new Lazy<IReadOnlyList<IPipelineStep>>(BuildOrderedSteps);
    }

    public IReadOnlyList<string> StepNames => _options.Steps;

    public void Validate() => _ = _orderedSteps.Value;

    public async Task<PipelineResult> RunAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var steps = _orderedSteps.Value;

        using var scope = _logger.BeginScope(new Dictionary<string, object> { ["JobId"] = context.JobId });

        var skipping = context.ResumeAfterStep is not null;
        if (skipping && !steps.Any(s => s is IPipelineCheckpoint && s.Name == context.ResumeAfterStep))
            throw new InvalidOperationException(
                $"Cannot resume after '{context.ResumeAfterStep}': it is not a checkpoint step of the pipeline.");

        foreach (var step in steps)
        {
            if (skipping)
            {
                skipping = !string.Equals(step.Name, context.ResumeAfterStep, StringComparison.Ordinal);
                continue;
            }

            context.Progress.Report(new StepProgress(step.Name, StepState.Started));
            var stopwatch = Stopwatch.StartNew();

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await step.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                var error = ToError(step.Name, ex, cancellationToken);
                // Cancellation (host shutdown) is expected: no stack trace, not an error.
                if (IsCancellation(ex, cancellationToken))
                    LogStepCancelled(step.Name, stopwatch.ElapsedMilliseconds);
                else
                    LogStepFailed(step.Name, stopwatch.ElapsedMilliseconds, error.Message, ex);
                context.Progress.Report(
                    new StepProgress(step.Name, StepState.Failed, error.Message, stopwatch.Elapsed));
                return PipelineResult.Failure(error);
            }

            stopwatch.Stop();

            if (context.PauseRequested)
            {
                if (step is not IPipelineCheckpoint)
                {
                    var error = new PipelineError(
                        step.Name, $"Внутренняя ошибка шага '{step.Name}': пауза возможна только в контрольной точке", null);
                    context.Progress.Report(
                        new StepProgress(step.Name, StepState.Failed, error.Message, stopwatch.Elapsed));
                    return PipelineResult.Failure(error);
                }

                LogPipelinePaused(step.Name);
                context.Progress.Report(new StepProgress(step.Name, StepState.Running, context.PauseMessage));
                return PipelineResult.Paused(step.Name);
            }

            LogStepCompleted(step.Name, stopwatch.ElapsedMilliseconds);
            if (context.StepSucceeded is { } stepSucceeded)
                await stepSucceeded(step, context.Artifacts, cancellationToken).ConfigureAwait(false);
            context.Progress.Report(
                new StepProgress(step.Name, StepState.Succeeded, Elapsed: stopwatch.Elapsed));
        }

        return PipelineResult.Success;
    }

    private static bool IsCancellation(Exception ex, CancellationToken cancellationToken) =>
        ex is OperationCanceledException && cancellationToken.IsCancellationRequested;

    private static PipelineError ToError(string stepName, Exception ex, CancellationToken cancellationToken) => ex switch
    {
        _ when IsCancellation(ex, cancellationToken) =>
            new PipelineError(stepName, "Выполнение отменено", null),
        PipelineException pipelineException =>
            new PipelineError(stepName, pipelineException.Message, pipelineException.Details),
        _ => new PipelineError(stepName, $"Внутренняя ошибка шага '{stepName}': {ex.Message}", ex.ToString()),
    };

    private List<IPipelineStep> BuildOrderedSteps()
    {
        var byName = new Dictionary<string, IPipelineStep>(StringComparer.Ordinal);
        foreach (var step in _registeredSteps)
        {
            if (!byName.TryAdd(step.Name, step))
                throw new PipelineConfigurationException(
                    $"Pipeline step '{step.Name}' is registered more than once " +
                    $"({byName[step.Name].GetType().Name}, {step.GetType().Name}).");
        }

        if (_options.Steps.Count == 0)
            throw new PipelineConfigurationException("Pipeline has no steps configured (Pipeline:Steps).");

        var ordered = new List<IPipelineStep>(_options.Steps.Count);
        var available = new HashSet<string>(StringComparer.Ordinal);

        foreach (var name in _options.Steps)
        {
            if (!byName.TryGetValue(name, out var step))
                throw new PipelineConfigurationException(
                    $"Pipeline step '{name}' is not registered. Registered steps: " +
                    $"{(byName.Count == 0 ? "<none>" : string.Join(", ", byName.Keys.Order(StringComparer.Ordinal)))}.");

            foreach (var read in step.Reads)
            {
                if (!available.Contains(read.Name))
                    throw new PipelineConfigurationException(
                        $"Pipeline step '{name}' reads artifact '{read.Name}', " +
                        "which is not written by any preceding step.");
            }

            foreach (var write in step.Writes)
                available.Add(write.Name);

            // A resumed pipeline has only the checkpoint's artifacts.
            if (step is IPipelineCheckpoint)
                available.IntersectWith(step.Writes.Select(w => w.Name));

            ordered.Add(step);
        }

        foreach (var required in _options.RequiredArtifacts)
        {
            if (!available.Contains(required))
                throw new PipelineConfigurationException(
                    $"Required artifact '{required}' is not produced by the pipeline " +
                    $"({string.Join(" → ", _options.Steps)}).");
        }

        return ordered;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Step {Step} completed in {ElapsedMs} ms")]
    private partial void LogStepCompleted(string step, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Step {Step} failed after {ElapsedMs} ms: {ErrorMessage}")]
    private partial void LogStepFailed(string step, long elapsedMs, string errorMessage, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pipeline paused after step {Step}")]
    private partial void LogPipelinePaused(string step);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Step {Step} cancelled after {ElapsedMs} ms")]
    private partial void LogStepCancelled(string step, long elapsedMs);
}
