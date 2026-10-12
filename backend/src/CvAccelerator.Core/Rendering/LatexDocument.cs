namespace CvAccelerator.Core.Rendering;

/// <summary>Rendered LaTeX source.</summary>
/// <param name="Source">Contents of cv.tex.</param>
/// <param name="AssetsDirectory">
/// Absolute path to the template directory: the compiler copies everything from it except *.scriban and *.md.
/// </param>
/// <param name="Layout">Layout parameters the source was rendered with.</param>
public sealed record LatexDocument(string Source, string AssetsDirectory, LayoutOptions Layout);
