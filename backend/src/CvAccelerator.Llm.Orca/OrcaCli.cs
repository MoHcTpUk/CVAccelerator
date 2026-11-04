using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using CvAccelerator.Core.Processes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.Orca;

/// <summary>
/// Typed wrapper over the Orca CLI (protocol: docs/orca-integration.md §4). Every call passes <c>--json</c>, arguments
/// as a list and an environment without <see cref="OrcaOptions.RemoveEnvironmentPrefixes"/> variables.
/// </summary>
public sealed partial class OrcaCli(IProcessRunner processRunner, IOptions<OrcaOptions> options, ILogger<OrcaCli> logger)
{
    /// <summary>Message types that wake <c>check --wait</c>.</summary>
    public const string WaitTypes = "worker_done,escalation,question";

    /// <summary>Extra process time of <c>worker-start</c> over its <c>--timeout-ms</c>.</summary>
    public static readonly TimeSpan WorkerStartProcessMargin = TimeSpan.FromSeconds(30);

    private const int MaxDetailsJsonLength = 4000;
    private const int StderrTailLines = 10;
    private const int TranscriptTailMessages = 5;
    private const int TranscriptBlockLength = 400;
    private const int TranscriptTailLength = 2000;

    private OrcaOptions Options => options.Value;

    /// <summary><c>status</c>: never throws for a non-zero exit code or <c>ok: false</c> — that means "not reachable".</summary>
    public async Task<OrcaStatus> StatusAsync(CancellationToken ct)
    {
        var (result, response) = await RunAsync(["status"], [], Options.CommandTimeout, ct).ConfigureAwait(false);

        var reachable = result.ExitCode == 0
            && response is { Ok: true }
            && response.Result.GetBool("runtime", "reachable") == true;
        return new OrcaStatus(reachable, response?.Result.GetString("runtime", "appVersion"), FormatDetails(result));
    }

    /// <summary>Coordinator terminal: <c>terminal create</c> → handle.</summary>
    public async Task<string> CreateTerminalAsync(string selector, string title, CancellationToken ct)
    {
        var response = await InvokeAsync(["terminal", "create"], ["--worktree", selector, "--title", title], ct).ConfigureAwait(false);
        return response.Result.GetString("terminal", "handle")
            ?? throw MissingField(response, "result.terminal.handle");
    }

    /// <summary><c>terminal close --tab</c>. Asynchronous in Orca; repeated calls are ok.</summary>
    public Task CloseTerminalAsync(string handle, CancellationToken ct) =>
        InvokeAsync(["terminal", "close"], ["--terminal", handle, "--tab"], ct);

    /// <summary>Terminals of a worktree (handle, title).</summary>
    public async Task<IReadOnlyList<OrcaTerminal>> ListTerminalsAsync(string selector, CancellationToken ct)
    {
        var response = await InvokeAsync(["terminal", "list"], ["--worktree", selector], ct).ConfigureAwait(false);
        return [.. response.Result.GetArray("terminals")
            .Select(t => new OrcaTerminal(t.GetString("handle") ?? "", t.GetString("title")))];
    }

    /// <summary><c>orchestration run-create --objective … --from</c> → run id.</summary>
    public async Task<string> CreateRunAsync(string objective, string coordinator, CancellationToken ct)
    {
        var response = await InvokeAsync(
            ["orchestration", "run-create"], ["--objective", objective, "--from", coordinator], ct).ConfigureAwait(false);
        // Older Orca builds answer { run: { id } }, newer ones flatten it to { runId }.
        return response.Result.GetString("run", "id")
            ?? response.Result.GetString("runId")
            ?? throw MissingField(response, "result.run.id / result.runId");
    }

    /// <summary>
    /// <c>orchestration worker-start</c>. A failed start answers <c>ok: true</c> with exit code 1 and a non-"ready"
    /// state: that is returned, not thrown. <c>ok: false</c> throws.
    /// </summary>
    public async Task<WorkerStartResult> StartWorkerAsync(WorkerStartRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var startTimeout = Options.WorkerStartTimeout;
        OrcaResponse response;
        try
        {
            response = await InvokeAsync(
                ["orchestration", "worker-start"],
                [
                    "--spec", request.Spec,
                    "--worktree", request.Selector,
                    "--agent", request.OrcaAgentId,
                    "--model", request.ModelId,
                    "--run", request.RunId,
                    "--from", request.Coordinator,
                    "--timeout-ms", ToMilliseconds(startTimeout),
                ],
                ct,
                startTimeout + WorkerStartProcessMargin,
                allowNonZeroExit: true).ConfigureAwait(false);
        }
        catch (OrcaInvocationException ex) when (ex.ErrorCode == "agent_unconfigured")
        {
            throw new OrcaInvocationException(
                $"Агент '{request.OrcaAgentId}' не настроен в Orca", ex.Details, ex, ex.ErrorCode);
        }

        var result = response.Result;
        return new WorkerStartResult(
            State: result.GetString("state") ?? "",
            DispatchId: result.GetString("dispatchId"),
            TaskId: result.GetString("taskId"),
            EffectiveModel: result.GetString("launch", "effective", "model"),
            AgentTerminal: result.GetArray("effects")
                .FirstOrDefault(e => e.GetString("kind") == "terminal" && e.GetString("role") == "agent")
                .GetString("id"),
            FailedStage: result.GetString("failedStage") ?? result.GetString("stage"),
            LastError: result.GetString("lastError"),
            ExitCode: response.ExitCode,
            Details: response.Details);
    }

    /// <summary>
    /// <c>orchestration check</c>: with <paramref name="wait"/> — <c>--wait --types … --timeout-ms</c>; with
    /// <paramref name="ack"/> — acknowledges that delivery first.
    /// </summary>
    public async Task<CheckResult> CheckAsync(
        string coordinator, string runId, string? ack, TimeSpan? wait, CancellationToken ct)
    {
        List<string> args = ["--terminal", coordinator, "--run", runId];
        if (ack is not null)
            args.AddRange(["--ack", ack]);
        if (wait is { } slice)
            args.AddRange(["--wait", "--types", WaitTypes, "--timeout-ms", ToMilliseconds(slice)]);

        var timeout = wait is { } w ? w + Options.CommandTimeout : Options.CommandTimeout;
        var response = await InvokeAsync(["orchestration", "check"], args, ct, timeout).ConfigureAwait(false);

        var result = response.Result;
        return new CheckResult(
            result.GetString("deliveryId"),
            [.. result.GetArray("messages").Select(ParseMessage)],
            result.GetBool("timedOut") == true);
    }

    /// <summary><c>orchestration worker-show</c>: the fields used to detect a stuck worker (§5).</summary>
    public async Task<WorkerObservation> ShowWorkerAsync(string dispatchId, CancellationToken ct)
    {
        var response = await InvokeAsync(["orchestration", "worker-show"], ["--dispatch", dispatchId], ct).ConfigureAwait(false);

        var result = response.Result;
        var agentWait = result.Get("observation", "agentWait");
        return new WorkerObservation(
            Activity: result.GetString("projection", "stage", "activity"),
            Outcome: result.GetString("projection", "outcome"),
            Liveness: result.GetString("projection", "liveness", "verdict"),
            AgentWait: agentWait is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } wait
                ? wait.GetRawText()
                : null,
            OwnershipState: result.GetString("terminalResource", "ownershipState"));
    }

    /// <summary><c>orchestration worker-read</c>: the last messages of the worker's transcript (read before stop).</summary>
    public async Task<WorkerTranscriptTail> ReadWorkerAsync(string dispatchId, CancellationToken ct)
    {
        var response = await InvokeAsync(
            ["orchestration", "worker-read"],
            ["--dispatch", dispatchId, "--limit", (TranscriptTailMessages * 4).ToString(CultureInfo.InvariantCulture)],
            ct).ConfigureAwait(false);

        var messages = response.Result.GetArray("transcript", "messages")
            .Select(m => (Role: m.GetString("role") ?? "?", Text: JoinBlocks(m)))
            .Where(m => m.Text.Length > 0)
            .ToList();

        var lastAssistant = messages.LastOrDefault(m => m.Role == "assistant").Text;
        var tail = new StringBuilder();
        foreach (var (role, text) in messages.TakeLast(TranscriptTailMessages))
            tail.Append(role).Append(": ").AppendLine(Truncate(text, TranscriptBlockLength));

        var tailText = tail.ToString().TrimEnd();
        if (tailText.Length > TranscriptTailLength)
            tailText = "…" + tailText[^TranscriptTailLength..];

        return new WorkerTranscriptTail(lastAssistant, tailText);
    }

    /// <summary><c>orchestration worker-stop</c>. "stop_unknown" (exit 1, <c>ok: true</c>) is returned, not thrown.</summary>
    public async Task<WorkerStopResult> StopWorkerAsync(string dispatchId, CancellationToken ct)
    {
        var response = await InvokeAsync(
            ["orchestration", "worker-stop"], ["--dispatch", dispatchId], ct, allowNonZeroExit: true).ConfigureAwait(false);
        return new WorkerStopResult(response.Result.GetString("state"), response.Result.GetString("lastError"));
    }

    /// <summary><c>orchestration worker-release</c> → state ("released", "already_released", …).</summary>
    public async Task<string?> ReleaseWorkerAsync(string dispatchId, CancellationToken ct)
    {
        var response = await InvokeAsync(["orchestration", "worker-release"], ["--dispatch", dispatchId], ct).ConfigureAwait(false);
        return response.Result.GetString("state");
    }

    /// <summary><c>orchestration worker-abandon</c>: leaves a user-owned terminal to the user.</summary>
    public async Task<string?> AbandonWorkerAsync(string dispatchId, CancellationToken ct)
    {
        var response = await InvokeAsync(["orchestration", "worker-abandon"], ["--dispatch", dispatchId], ct).ConfigureAwait(false);
        return response.Result.GetString("state");
    }

    /// <summary>
    /// <c>orchestration worker-list --run</c>: workers of one Run (used to verify cleanup). Without <c>--run</c> Orca
    /// scopes the list to the caller's bound Run when called from an Orca terminal, even with a clean environment.
    /// </summary>
    public async Task<IReadOnlyList<OrcaWorker>> ListWorkersAsync(string runId, CancellationToken ct)
    {
        var response = await InvokeAsync(["orchestration", "worker-list"], ["--run", runId], ct).ConfigureAwait(false);
        return [.. response.Result.GetArray("workers").Select(w => new OrcaWorker(
            w.GetString("dispatchId") ?? "", w.GetString("runId"), w.GetString("workerState"), w.GetString("terminalState")))];
    }

    /// <summary>
    /// Runs a command and requires exit code 0 and <c>ok: true</c> (or only <c>ok: true</c> with
    /// <paramref name="allowNonZeroExit"/>).
    /// </summary>
    private async Task<OrcaResponse> InvokeAsync(
        string[] command,
        IReadOnlyList<string> arguments,
        CancellationToken ct,
        TimeSpan? timeout = null,
        bool allowNonZeroExit = false)
    {
        var name = string.Join(' ', command);
        var (result, response) = await RunAsync(command, arguments, timeout ?? Options.CommandTimeout, ct).ConfigureAwait(false);

        if (response is null)
            throw new OrcaInvocationException(
                $"Orca CLI: команда '{name}' завершилась ошибкой: код {result.ExitCode}, ответ не в формате JSON",
                FormatDetails(result));

        if (!response.Ok)
        {
            var code = response.Root.GetString("error", "code");
            var message = response.Root.GetString("error", "message") ?? code ?? "неизвестная ошибка";
            throw code == "selector_not_found"
                ? new OrcaInvocationException(
                    "Рабочая папка воркеров не зарегистрирована в Orca: запустите scripts/orca-setup-workspace.sh",
                    response.Details, errorCode: code)
                : new OrcaInvocationException(
                    $"Orca CLI: команда '{name}' завершилась ошибкой: {message}", response.Details, errorCode: code);
        }

        if (result.ExitCode != 0 && !allowNonZeroExit)
            throw new OrcaInvocationException(
                $"Orca CLI: команда '{name}' завершилась ошибкой: код {result.ExitCode}", response.Details);

        return response;
    }

    /// <summary>Runs the process; maps start failures and timeouts. Returns <c>null</c> response when stdout is not JSON.</summary>
    private async Task<(ProcessResult Result, OrcaResponse? Response)> RunAsync(
        string[] command, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct)
    {
        var name = string.Join(' ', command);
        var spec = new ProcessSpec
        {
            FileName = Options.ExecutablePath,
            Arguments = [.. command, .. arguments, "--json"],
            Timeout = timeout,
            Environment = BuildEnvironment(),
        };

        ProcessResult result;
        try
        {
            result = await processRunner.RunAsync(spec, ct).ConfigureAwait(false);
        }
        catch (ProcessStartException ex)
        {
            throw new OrcaInvocationException(
                $"Не найден исполняемый файл Orca CLI: '{Options.ExecutablePath}'. Проверьте Orca:ExecutablePath.",
                ex.InnerException?.Message ?? ex.Message,
                ex);
        }
        catch (ProcessTimeoutException ex)
        {
            throw new OrcaInvocationException(
                $"Orca CLI не ответил за {timeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} с (команда '{name}')",
                FormatDetails(ex.PartialStandardOutput, ex.PartialStandardError),
                ex);
        }

        LogCommand(name, result.ExitCode, (long)result.Duration.TotalMilliseconds);
        return (result, OrcaResponse.TryParse(result.StandardOutput, result.ExitCode, FormatDetails(result)));
    }

    /// <summary>All current variables with the configured prefixes, mapped to <c>null</c> (removed).</summary>
    private Dictionary<string, string?> BuildEnvironment()
    {
        var removed = new Dictionary<string, string?>(StringComparer.Ordinal);
        var prefixes = Options.RemoveEnvironmentPrefixes;
        if (prefixes.Count == 0)
            return removed;

        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && prefixes.Any(p => key.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                removed[key] = null;
        }

        return removed;
    }

    private static OrcaMessage ParseMessage(JsonElement message)
    {
        // payload is a string with JSON: {"taskId","dispatchId","outcome",...}.
        var payload = message.Get("payload");
        JsonElement? parsed = null;
        if (payload is { ValueKind: JsonValueKind.String } text)
        {
            try
            {
                using var document = JsonDocument.Parse(text.GetString() ?? "");
                parsed = document.RootElement.Clone();
            }
            catch (JsonException)
            {
            }
        }
        else if (payload is { ValueKind: JsonValueKind.Object } obj)
        {
            parsed = obj;
        }

        return new OrcaMessage(
            Id: message.GetString("id") ?? "",
            Type: message.GetString("type") ?? "",
            Subject: message.GetString("subject"),
            Body: message.GetString("body"),
            TaskId: parsed?.GetString("taskId"),
            DispatchId: parsed?.GetString("dispatchId"),
            Outcome: parsed?.GetString("outcome"));
    }

    /// <summary>Text, tool name or tool output of each block, whitespace collapsed: one line per message.</summary>
    private static string JoinBlocks(JsonElement message) =>
        string.Join(' ', string.Join(' ', message.GetArray("blocks")
                .Select(b => b.GetString("text") ?? b.GetString("name") ?? b.GetString("output") ?? ""))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static OrcaInvocationException MissingField(OrcaResponse response, string path) =>
        new($"Orca CLI вернул ответ без поля {path}", response.Details);

    private static string ToMilliseconds(TimeSpan value) =>
        ((long)value.TotalMilliseconds).ToString(CultureInfo.InvariantCulture);

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..length] + "…";

    private static string FormatDetails(ProcessResult result) =>
        FormatDetails(result.StandardOutput, result.StandardError, result.ExitCode);

    private static string FormatDetails(string stdout, string stderr, int? exitCode = null)
    {
        var details = new StringBuilder();
        if (exitCode is { } code)
            details.Append("exit code: ").Append(code).AppendLine();

        var json = stdout.Trim();
        if (json.Length > 0)
            details.AppendLine(Truncate(json, MaxDetailsJsonLength));

        // check --wait writes keepalive lines to stderr: only the last lines are useful.
        var stderrTail = stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .TakeLast(StderrTailLines)
            .ToList();
        if (stderrTail.Count > 0)
            details.AppendLine("stderr:").AppendJoin(Environment.NewLine, stderrTail);

        return details.ToString().TrimEnd();
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "orca {Command} exited with code {ExitCode} in {ElapsedMs} ms")]
    private partial void LogCommand(string command, int exitCode, long elapsedMs);
}

/// <summary>Parsed <c>--json</c> envelope: <c>{ ok, result | error{code, message, data} }</c>.</summary>
internal sealed record OrcaResponse(int ExitCode, bool Ok, JsonElement Root, string Details)
{
    public JsonElement Result => Root.Get("result") ?? default;

    public static OrcaResponse? TryParse(string stdout, int exitCode, string details)
    {
        if (string.IsNullOrWhiteSpace(stdout))
            return null;

        try
        {
            using var document = JsonDocument.Parse(stdout);
            var root = document.RootElement.Clone();
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            return new OrcaResponse(exitCode, root.GetBool("ok") == true, root, details);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed record OrcaStatus(bool Reachable, string? AppVersion, string Details);

public sealed record OrcaTerminal(string Handle, string? Title);

public sealed record OrcaWorker(string DispatchId, string? RunId, string? WorkerState, string? TerminalState);

public sealed record WorkerStartRequest(
    string Spec,
    string Selector,
    string OrcaAgentId,
    string ModelId,
    string RunId,
    string Coordinator);

public sealed record WorkerStartResult(
    string State,
    string? DispatchId,
    string? TaskId,
    string? EffectiveModel,
    string? AgentTerminal,
    string? FailedStage,
    string? LastError,
    int ExitCode,
    string Details)
{
    /// <summary>Success is exit code 0 and state "ready".</summary>
    public bool IsReady => ExitCode == 0 && State == "ready";
}

public sealed record OrcaMessage(
    string Id,
    string Type,
    string? Subject,
    string? Body,
    string? TaskId,
    string? DispatchId,
    string? Outcome);

public sealed record CheckResult(string? DeliveryId, IReadOnlyList<OrcaMessage> Messages, bool TimedOut);

/// <param name="AgentWait">Raw <c>observation.agentWait</c> when the agent waits for a human; <c>null</c> otherwise.</param>
public sealed record WorkerObservation(
    string? Activity,
    string? Outcome,
    string? Liveness,
    string? AgentWait,
    string? OwnershipState)
{
    /// <summary>The agent's turn ended while the dispatch is still unsettled (no worker_done).</summary>
    public bool TurnEndedWithoutReport => Activity == "done" && Outcome == "in_progress";
}

public sealed record WorkerStopResult(string? State, string? LastError);

public sealed record WorkerTranscriptTail(string? LastAssistantText, string Tail);

internal static class JsonElementExtensions
{
    public static JsonElement? Get(this JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
                return null;
        }

        return current;
    }

    public static string? GetString(this JsonElement element, params string[] path) =>
        element.Get(path) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static bool? GetBool(this JsonElement element, params string[] path) =>
        element.Get(path) is { ValueKind: JsonValueKind.True or JsonValueKind.False } value ? value.GetBoolean() : null;

    public static IEnumerable<JsonElement> GetArray(this JsonElement element, params string[] path) =>
        element.Get(path) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : [];
}
