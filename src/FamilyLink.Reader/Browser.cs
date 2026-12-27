using System.Runtime.Versioning;
using Microsoft.Win32;

namespace FamilyLink.Reader;

/// <summary>The browsers that can read Family Link. Each needs a sign-in of its own.</summary>
public enum BrowserKind { Edge, Chrome }

/// <summary>Finds the browsers that are installed on this PC.</summary>
public static class Browser
{
  /// <returns>The path of the browser, or <see langword="null"/> when it is not installed.</returns>
  [SupportedOSPlatform("windows")]
  public static string? Find(BrowserKind kind)
  {
    var program = kind == BrowserKind.Chrome ? "chrome.exe" : "msedge.exe";
    foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
    {
      using var key = hive.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\App Paths\{program}");
      if (key?.GetValue(null) is string path && File.Exists(path.Trim('"')))
      {
        return path.Trim('"');
      }
    }
    return null;
  }
}
