using System.Runtime.CompilerServices;

namespace FamilyLink.Reader.Tests;

/// <summary>A test in a real, hidden browser. It only runs on Windows, where Edge is always there.</summary>
public sealed class BrowserFactAttribute : FactAttribute
{
  public BrowserFactAttribute([CallerFilePath] string? file = null, [CallerLineNumber] int line = 0) : base(file, line)
  {
    if (!OperatingSystem.IsWindows())
    {
      Skip = "Needs Windows and Edge.";
    }
  }
}
