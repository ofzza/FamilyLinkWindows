using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FamilyLinkWindows.Messages;
using Microsoft.Win32;

namespace FamilyLinkWindows;

/// <summary>What the apps of the child and of the parent need on a PC, besides their files.</summary>
internal static class AppSetup
{
  /// <summary>Where Windows looks up who sends a notification: the key, and the name to show.</summary>
  public static readonly IReadOnlyList<(string Key, string Name)> Notifications =
  [
    (@"SOFTWARE\Classes\AppUserModelId\" + ChildAppNames.NotificationId, Texts.AppName),
    (@"SOFTWARE\Classes\AppUserModelId\" + ParentAppNames.NotificationId, ParentTexts.AppName),
  ];

  public static string DesktopRuntimeIsMissing =>
    $"This needs the .NET Desktop Runtime {Environment.Version.Major}, which shows the windows for the child and for you. Get it from https://dotnet.microsoft.com/download/dotnet/{Environment.Version.Major}.0 and try again. Nothing was changed.";

  /// <param name="runtime">The folder of the runtime that this program uses, such as <c>dotnet\shared\Microsoft.NETCore.App\10.0.1</c>.</param>
  public static bool HasDesktopRuntime(string? runtime = null)
  {
    var shared = Path.GetDirectoryName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(runtime ?? RuntimeEnvironment.GetRuntimeDirectory())))!;
    var desktop = Path.Combine(shared, "Microsoft.WindowsDesktop.App");
    return Directory.Exists(desktop) && Directory.EnumerateDirectories(desktop, $"{Environment.Version.Major}.*").Any();
  }

  /// <summary>Without this, Windows shows no notifications of the apps. Can be repeated.</summary>
  [SupportedOSPlatform("windows")]
  public static void AddNotifications()
  {
    foreach (var (path, name) in Notifications)
    {
      using var key = Registry.LocalMachine.CreateSubKey(path);
      key.SetValue("DisplayName", name);
    }
  }

  [SupportedOSPlatform("windows")]
  public static void RemoveNotifications()
  {
    foreach (var (path, _) in Notifications)
    {
      Registry.LocalMachine.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
    }
  }

  /// <summary>
  /// Gives the parent's app to whoever is at the PC, the first time that a version with it is installed. Nobody gets it
  /// when that is a child, or when nobody is there, such as over SSH.
  /// </summary>
  /// <param name="settingsFile">The settings of the installed program.</param>
  /// <param name="user">Who is at the PC.</param>
  /// <returns>What to tell the parent, or <see langword="null"/>.</returns>
  public static string? AddFirstParent(string settingsFile, Named? user)
  {
    try
    {
      var settings = Settings.Load(settingsFile);
      if (settings.Parents is not null || user is null || settings.Find(user.Id) is not null)
      {
        return null;
      }
      Settings.Change(settingsFile, s => s.SetParent(user, isParent: true));
      return $"{user.Name} gets the parent's app, with an icon next to the clock. It also comes back after the next sign-in to Windows. --setup can give it to others.";
    }
    catch (SettingsException e)
    {
      return $"Nobody gets the parent's app yet. {e.Message}";
    }
  }
}
