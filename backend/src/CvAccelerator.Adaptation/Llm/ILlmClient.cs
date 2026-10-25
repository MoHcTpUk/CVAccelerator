namespace CvAccelerator.Adaptation.Llm;

/// <summary>An input file for the model. Implementations decide how to deliver it (file, inline text).</summary>
public sealed record LlmAttachment(string FileName, string Content);

public sealed record LlmRequest
{
    /// <summary>Full instructions for the model.</summary>
    public required string Prompt { get; init; }

    public IReadOnlyList<LlmAttachment> Attachments { get; init; } = [];

    /// <summary>File the model writes its answer to, e.g. "adapted-cv.json".</summary>
    public required string OutputFileName { get; init; }

    /// <summary>
    /// Optional file the model writes its report to (Markdown, for the UI), e.g. "summary.md"; becomes
    /// <see cref="LlmResponse.Summary"/>.
    /// </summary>
    public string? SummaryFileName { get; init; }

    /// <summary>Provider id from <see cref="LlmProviderCatalog"/>, e.g. "orca".</summary>
    public required string ProviderId { get; init; }

    /// <summary>Agent id of the provider, e.g. "claude-code"; <c>null</c> for a provider without agents.</summary>
    public string? AgentId { get; init; }

    public required string ModelId { get; init; }

    /// <summary><c>null</c> — the implementation's default.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Job id: used in folder names and logs.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Intermediate statuses for the UI (Russian).</summary>
    public IProgress<string>? Progress { get; init; }
}

/// <param name="Content">Content of <see cref="LlmRequest.OutputFileName"/>.</param>
/// <param name="Summary">The agent's own report of what it did, for the UI; <c>null</c> if it gave none.</param>
public sealed record LlmResponse(string Content, string? Summary = null);

public interface ILlmClient
{
    /// <summary>Runs the request and returns the output file and the agent's report. No retries.</summary>
    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct);
}
