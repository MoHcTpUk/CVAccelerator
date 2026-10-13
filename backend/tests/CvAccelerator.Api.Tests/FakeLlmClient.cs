using CvAccelerator.Adaptation.Llm;

namespace CvAccelerator.Api.Tests;

/// <summary>Answers with a fixed text; optionally waits for <see cref="Release"/> before answering.</summary>
public sealed class FakeLlmClient(Func<LlmRequest, string> answer, bool waitForSignal = false) : ILlmClient
{
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _entered = new(0);
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    /// <summary>The agent's report returned with every answer.</summary>
    public string? Summary { get; init; }

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        _entered.Release();

        if (waitForSignal)
            await _release.Task.WaitAsync(ct);

        return new LlmResponse(answer(request), Summary);
    }

    /// <summary>Waits until the client has been called (once more).</summary>
    public Task WaitEnteredAsync(CancellationToken ct) => _entered.WaitAsync(TimeSpan.FromSeconds(30), ct)
        .ContinueWith(t => t.Result.ShouldBeTrue("the LLM client was not called within 30 s"), ct);

    public void Release() => _release.TrySetResult();
}
