using CvAccelerator.Core.Pipeline;
using CvAccelerator.Core.Rendering;

namespace CvAccelerator.Rendering.Latex;

/// <summary>Renders the adapted CV to LaTeX with the default layout.</summary>
public sealed class RenderLatexStep(ILatexRenderer renderer) : IPipelineStep
{
    public const string StepName = "render-latex";

    public string Name => StepName;

    public IReadOnlyCollection<ArtifactKey> Reads { get; } = [ArtifactKeys.AdaptedCv];

    public IReadOnlyCollection<ArtifactKey> Writes { get; } = [ArtifactKeys.Latex];

    public Task ExecuteAsync(PipelineContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var cv = context.Artifacts.Get(ArtifactKeys.AdaptedCv);
        context.Artifacts.Set(ArtifactKeys.Latex, renderer.Render(cv, LayoutOptions.Default));

        return Task.CompletedTask;
    }
}
