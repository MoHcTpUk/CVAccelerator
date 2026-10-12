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

    /// <summary>Agent id from the catalog, e.g. "claude-code".</summary>
    public required string AgentId { get; init; }

    public required string ModelId { get; init; }

    /// <summary><c>null</c> — the implementation's default.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Job id: used in folder names and logs.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Intermediate statuses for the UI (Russian).</summary>
    public IProgress<string>? Progress { get; init; }
}

public interface ILlmClient
{
    /// <summary>Runs the request and returns the content of <see cref="LlmRequest.OutputFileName"/>. No retries.</summary>
    Task<string> CompleteAsync(LlmRequest request, CancellationToken ct);
}
