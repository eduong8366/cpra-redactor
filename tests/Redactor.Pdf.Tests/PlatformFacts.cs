namespace Redactor.Pdf.Tests;

/// <summary>A test that runs on Windows only, where System.Drawing (and so pdfSweep's image redaction) works.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Image redaction needs System.Drawing, which .NET supports on Windows only.";
        }
    }
}

/// <summary>A test of the behaviour where System.Drawing is not supported.</summary>
public sealed class NonWindowsFactAttribute : FactAttribute
{
    public NonWindowsFactAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Windows can redact images; this checks the refusal elsewhere.";
        }
    }
}
