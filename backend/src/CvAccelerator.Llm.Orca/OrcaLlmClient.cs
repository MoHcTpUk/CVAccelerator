using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CvAccelerator.Adaptation.Llm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.Orca;

/// <summary>
/// Provider "orca": <see cref="ILlmClient"/> over an Orca supervised worker (docs/orca-integration.md §3). The request
/// goes to an exchange folder, a Claude Code (or another <see cref="OrcaOptions.Agents"/> agent) worker writes the
/// output file and reports <c>worker_done</c>. Every job gets its own coordinator terminal and Run; everything is
/// cleaned up in <c>finally</c>. No retries.
/// </summary>
public sealed partial class OrcaLlmClient(
    OrcaCli cli,
    IOptions<OrcaOptions> options,
    TimeProvider timeProvider,
    ILogger<OrcaLlmClient> logger) : ILlmProvider
{
    public const string ProviderId = "orca";

    public const string InstructionsFileName = "instructions.md";

    public string Id => ProviderId;

    public string DisplayName => "Orca";

    public IReadOnlyList<LlmAgentInfo>? Agents =>
        [.. options.Value.Agents.Select(a => new LlmAgentInfo(a.Id, a.DisplayName, [.. a.Models]))];

    public string? DefaultModelId => null;

    public Task<IReadOnlyList<LlmModelInfo>> GetModelsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LlmModelInfo>>([]);

    private const int MaxCorrelationLength = 64;
    private const int MaxMessageTailLength = 300;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var o = options.Value;
        var agent = o.Agents.FirstOrDefault(a =>
            string.Equals(a.Id, request.AgentId, StringComparison.Ordinal)
            && a.Models.Contains(request.ModelId, StringComparer.Ordinal))
            ?? throw new OrcaInvocationException(
                $"Неизвестный агент '{request.AgentId}' или модель '{request.ModelId}': их нет в каталоге агентов (Orca:Agents).");

        var correlation = SanitizeCorrelationId(request.CorrelationId);
        var jobDirectory = Path.Combine(
            o.GetJobsPath(), $"{correlation}-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4))}");
        var session = new WorkerSession(correlation, jobDirectory);
        var started = timeProvider.GetTimestamp();

        using var scope = logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlation });
        try
        {
            await EnsureRuntimeAsync(ct).ConfigureAwait(false);
            var (outputPath, summaryPath) = PrepareExchangeDirectory(o, jobDirectory, request);

            var selector = o.GetWorktreeSelector();
            session.Coordinator = await cli.CreateTerminalAsync(selector, $"{o.CoordinatorTitle} {correlation}", ct)
                .ConfigureAwait(false);
            session.RunId = await cli.CreateRunAsync($"cv-accelerator {correlation}", session.Coordinator, ct)
                .ConfigureAwait(false);

            var start = await cli.StartWorkerAsync(
                new WorkerStartRequest(
                    BuildSpec(
                        o.ToWorkerPath(jobDirectory),
                        o.ToWorkerPath(Path.Combine(jobDirectory, InstructionsFileName)),
                        o.ToWorkerPath(outputPath),
                        summaryPath is null ? null : o.ToWorkerPath(summaryPath)),
                    selector,
                    agent.OrcaAgentId,
                    request.ModelId,
                    session.RunId,
                    session.Coordinator),
                ct).ConfigureAwait(false);
            session.DispatchId = start.DispatchId;
            session.TaskId = start.TaskId;

            if (!start.IsReady)
            {
                // The terminal created by a failed start belongs to the dispatch: worker-release closes it.
                session.Settled = true;
                throw new OrcaInvocationException(
                    $"Не удалось запустить агента '{agent.DisplayName}' (модель '{request.ModelId}'): " +
                    $"{start.FailedStage ?? start.State}/{start.LastError ?? "unknown"}",
                    start.Details);
            }

            LogWorkerReady(session.RunId, start.DispatchId!, agent.OrcaAgentId, start.EffectiveModel ?? request.ModelId,
                (long)timeProvider.GetElapsedTime(started).TotalMilliseconds);
            request.Progress?.Report("Агент запущен");

            var done = await WaitForWorkerDoneAsync(session, request, started, request.Timeout ?? o.WorkerTimeout, ct)
                .ConfigureAwait(false);
            session.Settled = true;
            LogWorkerDone(done.Outcome ?? "?", done.Subject ?? "", (long)timeProvider.GetElapsedTime(started).TotalMilliseconds);

            if (done.Outcome != "succeeded")
                throw new OrcaInvocationException($"Агент сообщил о неудаче: {done.Subject}", done.Body);

            if (!File.Exists(outputPath))
                throw new OrcaInvocationException(
                    $"Агент завершил работу, но не создал файл {request.OutputFileName}",
                    $"worker_done: {done.Subject}{Environment.NewLine}{done.Body}");

            var content = await File.ReadAllTextAsync(outputPath, ct).ConfigureAwait(false);
            return new LlmResponse(content, await ReadSummaryAsync(summaryPath, done, ct).ConfigureAwait(false));
        }
        finally
        {
            await CleanupAsync(session).ConfigureAwait(false);
            LogFinished((long)timeProvider.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    private async Task EnsureRuntimeAsync(CancellationToken ct)
    {
        var status = await cli.StatusAsync(ct).ConfigureAwait(false);
        if (!status.Reachable)
            throw new OrcaInvocationException(
                "Orca не запущена или недоступна. Запустите приложение Orca и повторите.", status.Details);
    }

    /// <summary>The summary file if the worker wrote one, otherwise the worker_done body (its report anyway).</summary>
    private static async Task<string?> ReadSummaryAsync(string? summaryPath, OrcaMessage done, CancellationToken ct)
    {
        var summary = summaryPath is not null && File.Exists(summaryPath)
            ? await File.ReadAllTextAsync(summaryPath, ct).ConfigureAwait(false)
            : null;
        if (string.IsNullOrWhiteSpace(summary))
            summary = done.Body;
        return string.IsNullOrWhiteSpace(summary) ? null : summary.Trim();
    }

    /// <summary>Writes the attachments and instructions.md; returns the output and summary file paths.</summary>
    private static (string Output, string? Summary) PrepareExchangeDirectory(OrcaOptions o, string jobDirectory, LlmRequest request)
    {
        var workspace = o.GetWorkspacePath();
        if (!Directory.Exists(workspace))
            throw new OrcaInvocationException(
                $"Рабочая папка воркеров не настроена: {workspace}. Запустите scripts/orca-setup-workspace.sh");

        Directory.CreateDirectory(jobDirectory);
        foreach (var attachment in request.Attachments)
            File.WriteAllText(Path.Combine(jobDirectory, RequireFileName(attachment.FileName)), attachment.Content, Utf8NoBom);
        File.WriteAllText(Path.Combine(jobDirectory, InstructionsFileName), request.Prompt, Utf8NoBom);

        var outputPath = Path.Combine(jobDirectory, RequireFileName(request.OutputFileName));
        File.Delete(outputPath);
        var summaryPath = request.SummaryFileName is { } summary ? Path.Combine(jobDirectory, RequireFileName(summary)) : null;
        if (summaryPath is not null)
            File.Delete(summaryPath);
        return (outputPath, summaryPath);
    }

    /// <summary>A short spec: the data stays in files and never reaches argv. Paths are as the worker sees them.</summary>
    internal static string BuildSpec(string jobDirectory, string instructionsPath, string outputPath, string? summaryPath = null) =>
        $"CV Accelerator job. Job folder (absolute path): {jobDirectory}\n" +
        $"Read {instructionsPath} and do exactly what it says. " +
        (summaryPath is null
            ? $"The only file you may write is {outputPath}; do not create or modify any other files.\n"
            : $"The only files you may write are {outputPath} and the report {summaryPath}; " +
              "do not create or modify any other files.\n") +
        "When finished, send worker_done exactly once: --outcome succeeded if the instructions were carried out, " +
        "otherwise --outcome failed with the reason in --subject.";

    private async Task<OrcaMessage> WaitForWorkerDoneAsync(
        WorkerSession session, LlmRequest request, long started, TimeSpan timeout, CancellationToken ct)
    {
        var o = options.Value;
        var waitStarted = timeProvider.GetTimestamp();
        var idleObservations = 0;

        while (true)
        {
            var remaining = timeout - timeProvider.GetElapsedTime(waitStarted);
            if (remaining <= TimeSpan.Zero)
                break;

            var slice = Min(remaining, idleObservations > 0 ? Min(o.WaitSlice, o.IdleRecheckSlice) : o.WaitSlice);
            var check = await cli.CheckAsync(session.Coordinator!, session.RunId!, session.DeliveryToAck, slice, ct)
                .ConfigureAwait(false);
            session.DeliveryToAck = null;

            if (check.Messages.Count > 0)
            {
                // A delivery is the whole FIFO queue of the run; it is replayed until acknowledged.
                session.DeliveryToAck = check.DeliveryId;
                if (HandleMessages(session, check.Messages) is { } done)
                    return done;
                continue;
            }

            if (idleObservations == 0)
            {
                var minutes = (int)Math.Round(timeProvider.GetElapsedTime(started).TotalMinutes);
                request.Progress?.Report($"Агент работает: {minutes.ToString(CultureInfo.InvariantCulture)} мин");
            }

            var observation = await cli.ShowWorkerAsync(session.DispatchId!, ct).ConfigureAwait(false);
            if (observation.AgentWait is not null)
                throw new OrcaInvocationException(
                    "Агент ожидает действия пользователя в Orca; задача остановлена", observation.AgentWait);

            if (observation.Liveness == "exited")
                throw await TurnEndedAsync(session).ConfigureAwait(false);

            // Two observations in a row: rules out a worker_done sent between check and worker-show.
            idleObservations = observation.TurnEndedWithoutReport ? idleObservations + 1 : 0;
            if (idleObservations >= 2)
                throw await TurnEndedAsync(session).ConfigureAwait(false);
        }

        var tail = await ReadTranscriptTailAsync(session).ConfigureAwait(false);
        throw new OrcaInvocationException(
            $"Агент не завершил работу за {FormatDuration(timeout)}; задача остановлена", tail?.Tail);
    }

    /// <summary>"15 мин"; timeouts under a minute (tests, custom requests) — "30 с".</summary>
    internal static string FormatDuration(TimeSpan value) =>
        value >= TimeSpan.FromMinutes(1)
            ? $"{Math.Round(value.TotalMinutes).ToString(CultureInfo.InvariantCulture)} мин"
            : $"{Math.Ceiling(value.TotalSeconds).ToString(CultureInfo.InvariantCulture)} с";

    /// <summary>Returns our worker_done; throws for our escalation/question; skips heartbeats and foreign messages.</summary>
    private OrcaMessage? HandleMessages(WorkerSession session, IReadOnlyList<OrcaMessage> messages)
    {
        foreach (var message in messages)
        {
            var ours = message.DispatchId == session.DispatchId
                && (message.TaskId is null || session.TaskId is null || message.TaskId == session.TaskId);

            switch (message.Type)
            {
                case "worker_done" when ours:
                    return message;
                case "escalation" when ours:
                case "question":
                    // The backend cannot answer: without this the worker would hang until the deadline.
                    throw new OrcaInvocationException(
                        $"Агент запросил помощь, а задача неинтерактивна: {message.Subject ?? message.Body}",
                        message.Body);
                case "heartbeat":
                    break;
                default:
                    LogMessageSkipped(message.Type, message.Id, message.DispatchId ?? "");
                    break;
            }
        }

        return null;
    }

    private async Task<OrcaInvocationException> TurnEndedAsync(WorkerSession session)
    {
        var tail = await ReadTranscriptTailAsync(session).ConfigureAwait(false);
        var last = tail?.LastAssistantText is { Length: > 0 } text
            ? text.Length > MaxMessageTailLength ? text[..MaxMessageTailLength] + "…" : text
            : "нет";
        return new OrcaInvocationException(
            $"Агент завершил работу, не сообщив результат. Последний ответ агента: {last}", tail?.Tail);
    }

    /// <summary>worker-read for Details; must run before worker-stop (the archive is unavailable after it).</summary>
    private async Task<WorkerTranscriptTail?> ReadTranscriptTailAsync(WorkerSession session)
    {
        using var cts = new CancellationTokenSource(options.Value.CleanupTimeout);
        try
        {
            return await cli.ReadWorkerAsync(session.DispatchId!, cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OrcaInvocationException or OperationCanceledException)
        {
            LogCleanupFailed("worker-read", ex);
            return null;
        }
    }

    /// <summary>
    /// ack → release (settled) or stop → release (abandon if the terminal is user-owned) → close the coordinator →
    /// delete the exchange folder. Own token: the job token may already be cancelled. Errors are only logged.
    /// </summary>
    private async Task CleanupAsync(WorkerSession session)
    {
        var o = options.Value;
        using var cts = new CancellationTokenSource(o.CleanupTimeout);
        var ct = cts.Token;

        if (session.DeliveryToAck is { } delivery && session.Coordinator is not null && session.RunId is not null)
            await TryAsync("check --ack", () => cli.CheckAsync(session.Coordinator, session.RunId, delivery, null, ct)).ConfigureAwait(false);

        if (session.DispatchId is { } dispatch)
        {
            var release = true;
            if (!session.Settled)
            {
                var stop = await TryAsync("worker-stop", () => cli.StopWorkerAsync(dispatch, ct)).ConfigureAwait(false);
                if (stop?.State == "stop_unknown")
                {
                    // A human took over the worker's terminal: leave it to the user.
                    await TryAsync("worker-abandon", () => cli.AbandonWorkerAsync(dispatch, ct)).ConfigureAwait(false);
                    LogTerminalUserOwned(dispatch, stop.LastError ?? "");
                    release = false;
                }
            }

            if (release)
                await TryAsync("worker-release", () => cli.ReleaseWorkerAsync(dispatch, ct)).ConfigureAwait(false);
        }

        if (session.Coordinator is { } coordinator)
            await TryAsync("terminal close", () => cli.CloseTerminalAsync(coordinator, ct)).ConfigureAwait(false);

        if (!o.KeepExchangeDirectories && Directory.Exists(session.JobDirectory))
        {
            try
            {
                Directory.Delete(session.JobDirectory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogCleanupFailed("delete exchange folder", ex);
            }
        }
    }

    private async Task<T?> TryAsync<T>(string step, Func<Task<T>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OrcaInvocationException or OperationCanceledException)
        {
            LogCleanupFailed(step, ex);
            return default;
        }
    }

    private Task TryAsync(string step, Func<Task> action) =>
        TryAsync<bool>(step, async () =>
        {
            await action().ConfigureAwait(false);
            return true;
        });

    private static string RequireFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName || fileName is "." or "..")
            throw new ArgumentException($"'{fileName}' is not a plain file name.", nameof(fileName));
        return fileName;
    }

    internal static string SanitizeCorrelationId(string? correlationId)
    {
        if (string.IsNullOrWhiteSpace(correlationId))
            return "job";

        var chars = correlationId.Trim()
            .Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')
            .Take(MaxCorrelationLength)
            .ToArray();
        return new string(chars);
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private sealed class WorkerSession(string correlationId, string jobDirectory)
    {
        public string CorrelationId { get; } = correlationId;

        public string JobDirectory { get; } = jobDirectory;

        public string? Coordinator { get; set; }

        public string? RunId { get; set; }

        public string? DispatchId { get; set; }

        public string? TaskId { get; set; }

        /// <summary>worker_done received or worker-start failed: release, not stop.</summary>
        public bool Settled { get; set; }

        /// <summary>Delivery received but not yet acknowledged.</summary>
        public string? DeliveryToAck { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Orca worker ready: run {RunId}, dispatch {DispatchId}, agent {Agent}, model {Model}, after {ElapsedMs} ms")]
    private partial void LogWorkerReady(string runId, string dispatchId, string agent, string model, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Orca worker_done: outcome {Outcome}, subject \"{Subject}\", after {ElapsedMs} ms")]
    private partial void LogWorkerDone(string outcome, string subject, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Orca job finished (including cleanup) in {ElapsedMs} ms")]
    private partial void LogFinished(long elapsedMs);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Skipped Orca message {Type} {MessageId} (dispatch {DispatchId})")]
    private partial void LogMessageSkipped(string type, string messageId, string dispatchId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Agent terminal of dispatch {DispatchId} is owned by the user and left open: {Reason}")]
    private partial void LogTerminalUserOwned(string dispatchId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Orca cleanup step {Step} failed")]
    private partial void LogCleanupFailed(string step, Exception exception);
}
