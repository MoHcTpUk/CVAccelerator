using System.Collections.Concurrent;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.UserTexts;
using CvAccelerator.Infrastructure.Jobs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace CvAccelerator.Api.Tests;

/// <summary>
/// The API without PostgreSQL, Orca or Tectonic: jobs in memory, user texts in memory, one fake LLM provider ("fake",
/// model "m"). Only the job processor and the pipeline validation run in the background.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string ProviderId = "fake";
    public const string ModelId = "m";

    /// <summary>Configuration overrides, e.g. "Adaptation:Compress:MaxChars".</summary>
    public Dictionary<string, string?> Settings { get; init; } = [];

    public FakeProvider Llm { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Orca:Enabled", "false");
        builder.UseSetting("Workspace:Root", Directory.CreateTempSubdirectory("api-tests").FullName);
        foreach (var (key, value) in Settings)
            builder.UseSetting(key, value);

        builder.ConfigureTestServices(services =>
        {
            var background = services
                .Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType != typeof(JobProcessor)
                    && d.ImplementationType != typeof(PipelineValidationService))
                .ToList();
            foreach (var descriptor in background)
                services.Remove(descriptor);

            services.RemoveAll<IJobStore>();
            services.AddSingleton<IJobStore>(sp => sp.GetRequiredService<InMemoryJobStore>());
            services.RemoveAll<IUserTextStore>();
            services.AddSingleton<IUserTextStore, MemoryTexts>();
            services.AddSingleton<ILlmProvider>(Llm);
        });
    }

    /// <summary>Answers by output file: keywords, the adapted CV (<see cref="AdaptedCv"/>), the compressed CV (<see cref="CompressedCv"/>).</summary>
    public sealed class FakeProvider : ILlmProvider
    {
        public ConcurrentQueue<string> Calls { get; } = new();

        public CvDocument AdaptedCv { get; set; } = new();

        public CvDocument CompressedCv { get; set; } = new();

        public string Id => ProviderId;

        public string DisplayName => "Fake";

        public IReadOnlyList<LlmAgentInfo>? Agents => null;

        public string? DefaultModelId => ModelId;

        public Task<IReadOnlyList<LlmModelInfo>> GetModelsAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<LlmModelInfo>>([new LlmModelInfo(ModelId)]);

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct)
        {
            Calls.Enqueue(request.OutputFileName);
            return Task.FromResult(request.OutputFileName switch
            {
                "job-keywords.json" => new LlmResponse("""{"role":"Dev","required_skills":["C#"],"preferred_skills":[],"keywords":[]}"""),
                "adapted-cv.json" => new LlmResponse(CvJson.Serialize(AdaptedCv), "adapted"),
                "compressed-cv.json" => new LlmResponse(CvJson.Serialize(CompressedCv), "- **Навыки** — объединены"),
                var other => throw new InvalidOperationException($"Unexpected output file {other}"),
            });
        }
    }

    private sealed class MemoryTexts : IUserTextStore
    {
        private readonly ConcurrentDictionary<string, string> _texts = new();

        public Task<string?> GetAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(_texts.TryGetValue(key, out var text) ? text : null);

        public Task SaveAsync(string key, string text, CancellationToken ct = default)
        {
            _texts[key] = text;
            return Task.CompletedTask;
        }

        public Task<bool> DeleteAsync(string key, CancellationToken ct = default) => Task.FromResult(_texts.TryRemove(key, out _));
    }
}
