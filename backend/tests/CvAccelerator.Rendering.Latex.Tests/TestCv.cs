using CvAccelerator.Core.Cv;

namespace CvAccelerator.Rendering.Latex.Tests;

internal static class TestCv
{
    public static CvDocument LoadBaseCv() =>
        CvJson.Parse(File.ReadAllText(TestPaths.OutputFile("samples", "base-cv.json")));
}
