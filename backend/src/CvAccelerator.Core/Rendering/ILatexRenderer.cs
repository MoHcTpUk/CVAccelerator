using CvAccelerator.Core.Cv;

namespace CvAccelerator.Core.Rendering;

public interface ILatexRenderer
{
    /// <summary>Renders the CV to LaTeX with the given layout parameters.</summary>
    /// <exception cref="Pipeline.PipelineException">The template is missing or fails to parse or run.</exception>
    LatexDocument Render(CvDocument cv, LayoutOptions layout);
}
