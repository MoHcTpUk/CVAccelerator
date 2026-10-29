using CvAccelerator.Core.IO;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Llm.Orca;

/// <summary>An agent that Orca can launch, with the models offered to the user.</summary>
public sealed class OrcaAgentOptions
{
    /// <summary>Id used by the API, jobs and the history, e.g. "claude-code".</summary>
    public string Id { get; set; } = "";

    public string DisplayName { get; set; } = "";

    /// <summary>Value of <c>orca orchestration worker-start --agent</c>, e.g. "claude".</summary>
    public string OrcaAgentId { get; set; } = "";

    // Must stay empty here: the configuration binder appends to initial items.
    public List<string> Models { get; set; } = [];
}

/// <summary>How Orca and its agents see file paths.</summary>
public enum OrcaPathStyle
{
    /// <summary>Same paths as the API.</summary>
    Native,

    /// <summary>API in WSL, Orca on Windows: <c>/mnt/&lt;drive&gt;/…</c> is passed as <c>&lt;DRIVE&gt;:\…</c>.</summary>
    Windows,
}

/// <summary>Configuration section "Orca". Defaults come from docs/orca-integration.md §9.</summary>
public sealed class OrcaOptions
{
    public const string SectionName = "Orca";

    public static readonly IReadOnlyList<string> DefaultRemoveEnvironmentPrefixes = ["ORCA_"];

    /// <summary>Orca CLI: a name looked up in PATH or a path.</summary>
    public string ExecutablePath { get; set; } = "orca";

    /// <summary>Workers' folder registered in Orca (scripts/orca-setup-workspace.sh); resolved by <see cref="PathResolver"/>.</summary>
    public string WorkspacePath { get; set; } = "~/.cv-accelerator/orca-workspace";

    /// <summary>Value of <c>--worktree</c>; empty — <c>path:&lt;WorkspacePath&gt;</c>.</summary>
    public string WorktreeSelector { get; set; } = "";

    /// <summary>
    /// Paths in the worktree selector and the worker's spec; <see cref="OrcaPathStyle.Windows"/> requires
    /// <see cref="WorkspacePath"/> under <c>/mnt/&lt;drive&gt;</c>.
    /// </summary>
    public OrcaPathStyle WorkerPathStyle { get; set; } = OrcaPathStyle.Native;

    /// <summary>Subfolder of <see cref="WorkspacePath"/> with per-job exchange folders.</summary>
    public string JobsDirectory { get; set; } = "jobs";

    /// <summary>Process timeout of ordinary CLI commands.</summary>
    public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary><c>worker-start --timeout-ms</c> (until the worker is ready); the process gets 30 s more.</summary>
    public TimeSpan WorkerStartTimeout { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>Overall deadline for the worker's result (when <c>LlmRequest.Timeout</c> is not set).</summary>
    public TimeSpan WorkerTimeout { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary><c>--timeout-ms</c> of one <c>check --wait</c>; the process gets <see cref="CommandTimeout"/> more.</summary>
    public TimeSpan WaitSlice { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Shorter wait after the first "turn ended without worker_done" observation.</summary>
    public TimeSpan IdleRecheckSlice { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Budget of the whole cleanup; it uses its own token, not the job's.</summary>
    public TimeSpan CleanupTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Coordinator terminal title: "&lt;CoordinatorTitle&gt; &lt;jobId&gt;".</summary>
    public string CoordinatorTitle { get; set; } = "CV Accelerator";

    /// <summary>
    /// Environment variables with these prefixes are removed for child <c>orca</c> processes: an inherited
    /// ORCA_TERMINAL_HANDLE makes Orca reject <c>--from</c>. Default ["ORCA_"] is applied by PostConfigure.
    /// </summary>
    // Must stay empty here: the configuration binder appends to initial items.
    public List<string> RemoveEnvironmentPrefixes { get; set; } = [];

    /// <summary>Keep exchange folders after the job (debugging).</summary>
    public bool KeepExchangeDirectories { get; set; }

    /// <summary>Agents offered to the user, in this order.</summary>
    // Must stay empty here: the configuration binder appends to initial items.
    public List<OrcaAgentOptions> Agents { get; set; } = [];

    public string GetWorkspacePath() => PathResolver.Resolve(WorkspacePath);

    public string GetWorktreeSelector() =>
        string.IsNullOrWhiteSpace(WorktreeSelector) ? $"path:{ToWorkerPath(GetWorkspacePath())}" : WorktreeSelector;

    public string GetJobsPath() => Path.Combine(GetWorkspacePath(), JobsDirectory);

    /// <summary>An API path as Orca and its agents see it (<see cref="WorkerPathStyle"/>).</summary>
    public string ToWorkerPath(string path) => WorkerPathStyle switch
    {
        OrcaPathStyle.Windows => TryToWindowsPath(path)
            ?? throw new InvalidOperationException($"Path '{path}' is not under /mnt/<drive>: Orca on Windows cannot open it."),
        _ => path,
    };

    /// <summary><c>/mnt/d/a/b</c> → <c>D:\a\b</c>; null for a path outside <c>/mnt/&lt;drive&gt;</c>.</summary>
    internal static string? TryToWindowsPath(string path)
    {
        const string prefix = "/mnt/";
        if (!path.StartsWith(prefix, StringComparison.Ordinal)
            || path.Length < prefix.Length + 1
            || !char.IsAsciiLetter(path[prefix.Length])
            || (path.Length > prefix.Length + 1 && path[prefix.Length + 1] != '/'))
            return null;

        var rest = path[(prefix.Length + 1)..].TrimStart('/').Replace('/', '\\');
        return $"{char.ToUpperInvariant(path[prefix.Length])}:\\{rest}";
    }
}

/// <summary>Validates value formats only; whether the workspace exists is the health check's job.</summary>
public sealed class OrcaOptionsValidator : IValidateOptions<OrcaOptions>
{
    public ValidateOptionsResult Validate(string? name, OrcaOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ExecutablePath))
            errors.Add("Orca:ExecutablePath is required.");
        if (string.IsNullOrWhiteSpace(options.WorkspacePath))
            errors.Add("Orca:WorkspacePath is required.");
        else if (options.WorkerPathStyle == OrcaPathStyle.Windows
                 && OrcaOptions.TryToWindowsPath(options.GetWorkspacePath()) is null)
            errors.Add("Orca:WorkspacePath must be on a Windows drive (/mnt/<drive>/…) when Orca:WorkerPathStyle is Windows.");
        if (string.IsNullOrWhiteSpace(options.JobsDirectory)
            || Path.IsPathRooted(options.JobsDirectory)
            || options.JobsDirectory.Split('/', '\\').Any(part => part is ".." or "."))
            errors.Add("Orca:JobsDirectory must be a relative folder name inside the workspace.");
        if (string.IsNullOrWhiteSpace(options.CoordinatorTitle))
            errors.Add("Orca:CoordinatorTitle is required.");
        if (options.RemoveEnvironmentPrefixes.Any(string.IsNullOrEmpty))
            errors.Add("Orca:RemoveEnvironmentPrefixes must not contain empty prefixes.");

        RequirePositive(errors, nameof(options.CommandTimeout), options.CommandTimeout);
        RequirePositive(errors, nameof(options.WorkerStartTimeout), options.WorkerStartTimeout);
        RequirePositive(errors, nameof(options.WorkerTimeout), options.WorkerTimeout);
        RequirePositive(errors, nameof(options.WaitSlice), options.WaitSlice);
        RequirePositive(errors, nameof(options.IdleRecheckSlice), options.IdleRecheckSlice);
        RequirePositive(errors, nameof(options.CleanupTimeout), options.CleanupTimeout);
        ValidateAgents(errors, options.Agents);

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static void ValidateAgents(List<string> errors, List<OrcaAgentOptions> agents)
    {
        if (agents.Count == 0)
        {
            errors.Add("Orca:Agents: the agent catalog is empty.");
            return;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < agents.Count; i++)
        {
            var agent = agents[i];
            var label = string.IsNullOrWhiteSpace(agent.Id) ? $"Orca:Agents[{i}]" : $"Orca:Agents[{i}] '{agent.Id}'";

            if (string.IsNullOrWhiteSpace(agent.Id))
                errors.Add($"{label}: Id is required.");
            else if (!ids.Add(agent.Id))
                errors.Add($"{label}: duplicate Id.");

            if (string.IsNullOrWhiteSpace(agent.OrcaAgentId))
                errors.Add($"{label}: OrcaAgentId is required.");

            if (agent.Models.Count == 0)
                errors.Add($"{label}: at least one model is required.");
            else if (agent.Models.Any(string.IsNullOrWhiteSpace))
                errors.Add($"{label}: model ids must not be empty.");
        }
    }

    private static void RequirePositive(List<string> errors, string name, TimeSpan value)
    {
        if (value <= TimeSpan.Zero)
            errors.Add($"Orca:{name} must be positive.");
    }
}
