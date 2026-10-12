namespace CvAccelerator.Rendering.Latex;

/// <summary>Configuration section "Latex".</summary>
public sealed class LatexOptions
{
    public const string SectionName = "Latex";

    public const string TemplateFileName = "cv.tex.scriban";

    /// <summary>Directory with template folders; relative paths are resolved against the application directory.</summary>
    public string TemplatesRoot { get; set; } = "templates/latex";

    /// <summary>Template folder name inside <see cref="TemplatesRoot"/>.</summary>
    public string Template { get; set; } = "default";
}
