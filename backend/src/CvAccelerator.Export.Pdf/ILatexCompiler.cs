using CvAccelerator.Core.Rendering;

namespace CvAccelerator.Export.Pdf;

public interface ILatexCompiler
{
    /// <summary>
    /// Compiles the document in <paramref name="outputDirectory"/> (template assets and cv.tex are written there)
    /// and returns the PDF bytes.
    /// </summary>
    /// <exception cref="LatexCompilationException">Compilation failed, timed out or the compiler is missing.</exception>
    Task<byte[]> CompileAsync(LatexDocument document, DirectoryInfo outputDirectory, CancellationToken ct);
}
