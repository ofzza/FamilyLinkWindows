using System.Runtime.Versioning;
using Microsoft.Win32;

namespace FamilyLinkWindows;

/// <summary>
/// What the installer leaves on the PC: its uninstaller, and the entry under "Installed apps" of Windows. It only runs
/// <c>--install</c> and <c>--uninstall</c>, so both have to keep the entry right when somebody uses them in a terminal.
/// </summary>
/// <remarks>The names are the same as in <c>installer/FamilyLinkWindows.iss</c>, and must not change.</remarks>
internal static class InstallerEntry
{
  public const string AppId = "FamilyLinkWindows";
  public const string Key = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{AppId}_is1";
  public const string FolderName = "FamilyLinkWindows Installer";

  /// <summary>The installer sets this variable when it runs the program, as it then looks after the entry itself.</summary>
  public const string Marker = "FAMILYLINKWINDOWS_INSTALLER";

  public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), FolderName);

  public static string Version => typeof(InstallerEntry).Assembly.GetName().Version!.ToString(3);

  private static bool IsRunByInstaller => Environment.GetEnvironmentVariable(Marker) is not null;

  /// <summary>Lets Windows show the version that was installed over the one of the installer.</summary>
  [SupportedOSPlatform("windows")]
  public static void Update()
  {
    if (!IsRunByInstaller)
    {
      using var key = Registry.LocalMachine.OpenSubKey(Key, writable: true);
      key?.SetValue("DisplayVersion", Version);
    }
  }

  /// <summary>Removes both. Otherwise, Windows would go on listing a program that is gone.</summary>
  [SupportedOSPlatform("windows")]
  public static void Remove()
  {
    if (IsRunByInstaller)
    {
      return;
    }
    Registry.LocalMachine.DeleteSubKeyTree(Key, throwOnMissingSubKey: false);
    try
    {
      Directory.Delete(Folder, recursive: true);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      // It was never there, or somebody has just started it. Without the entry, nobody is led to it.
    }
  }
}
