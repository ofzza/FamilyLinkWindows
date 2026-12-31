using System.Runtime.Versioning;

namespace FamilyLinkWindows.Tests;

/// <summary>The installer is written in another language, so nothing else notices when the two no longer agree.</summary>
public sealed class InstallerEntryTests
{
  private static readonly string Script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "FamilyLinkWindows.iss"));

  /// <summary>It only compares texts, so it runs everywhere. The marker is for the name of the task.</summary>
  [Theory]
  [SupportedOSPlatform("windows")]
  [InlineData("AppId", InstallerEntry.AppId)]
  [InlineData("Folder", InstallerEntry.FolderName)]
  [InlineData("Marker", InstallerEntry.Marker)]
  [InlineData("RemovalTask", WindowsReaderUser.TaskName)]
  public void TheInstaller_UsesTheSameNames(string name, string value) =>
    Assert.Contains($"#define {name} \"{value}\"\n", Script, StringComparison.Ordinal);

  /// <summary>See AGENTS.md › "The names of the installer must not change". Older versions would be listed twice, or not be removed.</summary>
  [Fact]
  public void TheNames_StayAsTheyWere()
  {
    Assert.Equal(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FamilyLinkWindows_is1", InstallerEntry.Key);
    Assert.Equal("FamilyLinkWindows Installer", InstallerEntry.FolderName);
  }

  [Fact]
  public void TheVersion_HasThreeParts() => Assert.Matches(@"^\d+\.\d+\.\d+$", InstallerEntry.Version);
}
