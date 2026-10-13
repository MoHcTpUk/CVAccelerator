using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CvAccelerator.Core.Processes;

namespace CvAccelerator.Llm.Orca.Tests;

/// <summary>
/// Scripted <see cref="IProcessRunner"/> for the Orca CLI: matches the subcommand ("status", "terminal create",
/// "orchestration worker-start", …) and answers with fixtures. Each command has a queue of answers; the last one repeats.
/// </summary>
internal sealed partial class FakeOrca : IProcessRunner
{
    private readonly Dictionary<string, Queue<Func<ProcessSpec, CancellationToken, Task<ProcessResult>>>> _handlers = new();
    private readonly Lock _sync = new();

    public List<ProcessSpec> Calls { get; } = [];

    public IReadOnlyList<string> Commands
    {
        get
        {
            lock (_sync)
                return [.. Calls.Select(Describe)];
        }
    }

    /// <summary>Output file path taken from the worker-start spec.</summary>
    public string? WorkerOutputPath { get; private set; }

    public FakeOrca On(string command, string json, int exitCode = 0, string stderr = "") =>
        On(command, (_, _) => Task.FromResult(new ProcessResult(exitCode, json, stderr, TimeSpan.FromMilliseconds(5))));

    public FakeOrca On(string command, Func<ProcessSpec, CancellationToken, Task<ProcessResult>> handler)
    {
        if (!_handlers.TryGetValue(command, out var queue))
            _handlers[command] = queue = new Queue<Func<ProcessSpec, CancellationToken, Task<ProcessResult>>>();
        queue.Enqueue(handler);
        return this;
    }

    public FakeOrca Clear(string command)
    {
        _handlers.Remove(command);
        return this;
    }

    public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct = default)
    {
        var command = Command(spec);
        Func<ProcessSpec, CancellationToken, Task<ProcessResult>> handler;
        lock (_sync)
        {
            Calls.Add(spec);
            if (!_handlers.TryGetValue(command, out var queue) || queue.Count == 0)
                throw new InvalidOperationException($"Unexpected orca command: {Describe(spec)}");
            handler = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
        }

        if (command == "orchestration worker-start" && OutputPath().Match(Arg(spec, "--spec") ?? "") is { Success: true } match)
            WorkerOutputPath = match.Groups[1].Value;

        return handler(spec, ct);
    }

    public IReadOnlyList<ProcessSpec> CallsOf(string command)
    {
        lock (_sync)
            return [.. Calls.Where(c => Command(c) == command)];
    }

    public static string Command(ProcessSpec spec) =>
        spec.Arguments[0] is "orchestration" or "terminal" ? $"{spec.Arguments[0]} {spec.Arguments[1]}" : spec.Arguments[0];

    /// <summary>Command plus the flags that matter for sequences: "orchestration check --wait", "… --ack".</summary>
    public static string Describe(ProcessSpec spec)
    {
        var command = Command(spec);
        if (command != "orchestration check")
            return command;

        var flags = new List<string>();
        if (spec.Arguments.Contains("--ack"))
            flags.Add("--ack");
        if (spec.Arguments.Contains("--wait"))
            flags.Add("--wait");
        return flags.Count == 0 ? command : $"{command} {string.Join(' ', flags)}";
    }

    public static string? Arg(ProcessSpec spec, string name)
    {
        var index = spec.Arguments.ToList().IndexOf(name);
        return index >= 0 && index + 1 < spec.Arguments.Count ? spec.Arguments[index + 1] : null;
    }

    [GeneratedRegex("The only files? you may write (?:is|are) (.+?)(?: and the report .+?)?; do not")]
    private static partial Regex OutputPath();
}

internal static class Fixtures
{
    public const string Coordinator = "term_ed81294e-e644-40fa-9335-65baf41f7679";
    public const string RunId = "run_8cd577bcaf89";
    public const string DispatchId = "ctx_8368883c611a";
    public const string TaskId = "task_3ce5b07b57e4";
    public const string DeliveryId = "delivery_c4ec5badbe25";

    public static string Read(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>Fixture with dispatch/task ids replaced by those of <c>worker-start-ready.json</c>.</summary>
    public static string ForOurDispatch(string name) => OurIds(Read(name));

    public static string Edit(string name, Action<JsonNode> edit)
    {
        var node = JsonNode.Parse(ForOurDispatch(name))!;
        edit(node);
        return node.ToJsonString();
    }

    /// <summary>A check delivery with the given messages: (type, subject, payload dispatch id or null).</summary>
    public static string Delivery(string deliveryId, params (string Type, string Subject, string? DispatchId)[] messages) =>
        Edit("check-worker-done-succeeded.json", root =>
        {
            var result = root["result"]!;
            result["deliveryId"] = deliveryId;
            var template = result["messages"]![0]!;
            var array = new JsonArray();
            var i = 0;
            foreach (var (type, subject, dispatch) in messages)
            {
                var message = template.DeepClone();
                message["id"] = $"msg_test{i++}";
                message["type"] = type;
                message["subject"] = subject;
                message["payload"] = dispatch is null
                    ? null
                    : $"{{\"taskId\":\"{TaskId}\",\"dispatchId\":\"{dispatch}\",\"outcome\":\"succeeded\"}}";
                array.Add(message);
            }

            result["messages"] = array;
            result["count"] = messages.Length;
        });

    private static string OurIds(string json) =>
        Regex.Replace(Regex.Replace(json, "ctx_[0-9a-f]{12}", DispatchId), "task_[0-9a-f]{12}", TaskId);
}
