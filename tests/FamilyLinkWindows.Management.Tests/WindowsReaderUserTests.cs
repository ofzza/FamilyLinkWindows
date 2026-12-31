using System.Diagnostics;
using System.Runtime.Versioning;
using System.Xml.Linq;

namespace FamilyLinkWindows.Tests;

/// <summary>Only what changes nothing. The rest is in <see cref="RealInstallationTests"/>.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsReaderUserTests
{
  private static string Script()
  {
    var task = XDocument.Parse(WindowsReaderUser.CleanUpTask("S-1-5-21-1-1-1-1005"));
    var arguments = task.Descendants().Single(e => e.Name.LocalName == "Arguments").Value;
    const string Before = "-NoProfile -NonInteractive -Command \"";
    Assert.StartsWith(Before, arguments, StringComparison.Ordinal);
    return arguments[Before.Length..^1];
  }

  /// <summary>A quote inside would end the script early, and a line break the command line.</summary>
  [Fact]
  public void TheScriptOfTheTask_FitsIntoACommandLine()
  {
    Assert.DoesNotContain('"', Script());
    Assert.DoesNotContain('\n', Script());
    Assert.Contains("-not $user.Enabled", Script(), StringComparison.Ordinal);
  }

  /// <summary>It only runs once, at a start of Windows that nobody watches. This only checks it, without running it.</summary>
  [Fact]
  public async Task TheScriptOfTheTask_IsUnderstoodByPowerShell()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");
    var start = new ProcessStartInfo("powershell.exe") { RedirectStandardOutput = true };
    foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", "$errors = $null; [void][Management.Automation.Language.Parser]::ParseInput($env:TEST_SCRIPT, [ref]$null, [ref]$errors); $errors.Count" })
    {
      start.ArgumentList.Add(argument);
    }
    start.Environment["TEST_SCRIPT"] = Script();
    using var process = Process.Start(start)!;

    Assert.Equal("0", (await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken)).Trim());
  }
}
