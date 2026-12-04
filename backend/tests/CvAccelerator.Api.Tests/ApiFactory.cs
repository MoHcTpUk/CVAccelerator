using System.Collections.Concurrent;
using CvAccelerator.Adaptation.Llm;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using CvAccelerator.Core.Pipeline;
using CvAccelerator.Export.Pdf;
using CvAccelerator.Rendering.Latex;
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

    /// <summary>Replaces "render-latex" and "export-pdf" with steps that make a fake PDF without Tectonic.</summary>
    public bool FakePdf { get; init; }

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

            if (FakePdf)
            {
                var pdfSteps = services
                    .Where(d => d.ServiceType == typeof(IPipelineStep)
                        && (d.ImplementationType == typeof(RenderLatexStep) || d.ImplementationType == typeof(ExportPdfStep)))
                    .ToList();
                foreach (var descriptor in pdfSteps)
                    services.Remove(descriptor);
                services.AddSingleton<IPipelineStep>(new FakeStep(RenderLatexStep.StepName, []));
                services.AddSingleton<IPipelineStep>(new FakeStep(ExportPdfStep.StepName, [ArtifactKeys.Pdf]));
            }
        });
    }

    /// <summary>Answers by output file: keywords, the adapted CV (<see cref="AdaptedCv"/>), the compressed CV (<see cref="CompressedCv"/>).</summary>
    public sealed class FakeProvider : ILlmProvider
    {
        public ConcurrentQueue<string> Calls { get; } = new();

        public ConcurrentQueue<LlmRequest> Requests { get; } = new();

        /// <summary>The answer to the keyword extraction.</summary>
        public string KeywordsJson { get; set; } =
            """{"role":"Dev","required_skills":["C#"],"preferred_skills":[],"keywords":[]}""";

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
            Requests.Enqueue(request);
            return Task.FromResult(request.OutputFileName switch
            {
                "job-keywords.json" => new LlmResponse(KeywordsJson),
                "adapted-cv.json" => new LlmResponse(CvJson.Serialize(AdaptedCv), "adapted"),
                "compressed-cv.json" => new LlmResponse(CvJson.Serialize(CompressedCv), "- **Навыки** — объединены"),
                var other => throw new InvalidOperationException($"Unexpected output file {other}"),
            });
        }
    }

    /// <summary>A step that writes <paramref name="writes"/>: a one-byte PDF for <see cref="ArtifactKeys.Pdf"/>.</summary>
    private sealed class FakeStep(string name, IReadOnlyCollection<ArtifactKey> writes) : IPipelineStep
    {
        public string Name => name;

        public IReadOnlyCollection<ArtifactKey> Reads { get; } = [];

        public IReadOnlyCollection<ArtifactKey> Writes => writes;

        public Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
        {
            if (writes.Contains(ArtifactKeys.Pdf))
                context.Artifacts.Set(ArtifactKeys.Pdf, "%PDF"u8.ToArray());
            return Task.CompletedTask;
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
