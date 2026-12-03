using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Adaptation.Prompts;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.UserTexts;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Adaptation.Tests;

internal sealed class EmptyTexts : IUserTextStore
{
    public Task<string?> GetAsync(string key, CancellationToken ct = default) => Task.FromResult<string?>(null);

    public Task SaveAsync(string key, string text, CancellationToken ct = default) => Task.CompletedTask;

    public Task<bool> DeleteAsync(string key, CancellationToken ct = default) => Task.FromResult(false);
}

/// <summary>Answers each call with the next scripted answer (or throws the next scripted error) and records the requests.</summary>
internal sealed class ScriptedLlm(params object[] answers) : ILlmClient
{
    private readonly Queue<object> _answers = new(answers);

    public List<LlmRequest> Requests { get; } = [];

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct)
    {
        Requests.Add(request);
        return _answers.Dequeue() switch
        {
            LlmResponse response => Task.FromResult(response),
            Exception error => Task.FromException<LlmResponse>(error),
            var other => throw new InvalidOperationException($"Unexpected script item {other}"),
        };
    }
}

internal static class TestPrompts
{
    public static PromptLibrary Library() => new(new EmptyTexts());

    public static PromptBuilder Builder(int maxChars = CompressOptions.DefaultMaxChars, int maxAttempts = 2) =>
        new(Library(), Options(maxChars, maxAttempts));

    public static IOptions<CompressOptions> Options(int maxChars = CompressOptions.DefaultMaxChars, int maxAttempts = 2) =>
        Microsoft.Extensions.Options.Options.Create(new CompressOptions { MaxChars = maxChars, MaxAttempts = maxAttempts });
}
