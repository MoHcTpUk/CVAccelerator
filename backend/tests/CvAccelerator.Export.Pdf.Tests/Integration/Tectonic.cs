using System.Diagnostics;

namespace CvAccelerator.Export.Pdf.Tests.Integration;

internal static class Tectonic
{
    private static readonly Lazy<bool> Available = new(() =>
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("tectonic", "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null)
                return false;

            process.WaitForExit(10_000);
            return process.HasExited && process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    });

    public static void SkipIfMissing() =>
        Assert.SkipUnless(Available.Value, "tectonic is not installed (not found in PATH).");
}
