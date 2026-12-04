namespace CvAccelerator.Core.Cv;

/// <summary>
/// Length of a CV in visible characters: the text the LaTeX template prints on the page (<see cref="CvVisibleText"/>),
/// before LaTeX escaping, with the separators the template adds. Profile and project URLs, <c>meta</c>,
/// <c>$schema</c> and fields the template does not print are not counted.
/// </summary>
public static class CvTextLength
{
    public static int Count(CvDocument cv)
    {
        ArgumentNullException.ThrowIfNull(cv);

        return CvVisibleText.Pieces(cv)
            .Sum(p => p.Path is null ? p.Text.Length : CvVisibleText.VisibleLength(p.Text));
    }
}
