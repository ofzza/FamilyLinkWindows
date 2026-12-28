using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FamilyLinkWindows.Messages;
using Microsoft.Win32;

namespace FamilyLinkWindows;

/// <summary>What the child's app needs on a PC, besides its files.</summary>
internal static class ChildAppSetup
{
  /// <summary>Where Windows looks up who sends a notification.</summary>
  public const string NotificationKey = @"SOFTWARE\Classes\AppUserModelId\" + ChildAppNames.NotificationId;

  public static string DesktopRuntimeIsMissing =>
    $"This needs the .NET Desktop Runtime {Environment.Version.Major}, which shows the windows of the child's app. Get it from https://dotnet.microsoft.com/download/dotnet/{Environment.Version.Major}.0 and try again. Nothing was changed.";

  /// <param name="runtime">The folder of the runtime that this program uses, such as <c>dotnet\shared\Microsoft.NETCore.App\10.0.1</c>.</param>
  public static bool HasDesktopRuntime(string? runtime = null)
  {
    var shared = Path.GetDirectoryName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(runtime ?? RuntimeEnvironment.GetRuntimeDirectory())))!;
    var desktop = Path.Combine(shared, "Microsoft.WindowsDesktop.App");
    return Directory.Exists(desktop) && Directory.EnumerateDirectories(desktop, $"{Environment.Version.Major}.*").Any();
  }

  /// <summary>Without this, Windows shows no notifications of the app. Can be repeated.</summary>
  [SupportedOSPlatform("windows")]
  public static void AddNotifications()
  {
    using var key = Registry.LocalMachine.CreateSubKey(NotificationKey);
    key.SetValue("DisplayName", Texts.AppName);
  }

  [SupportedOSPlatform("windows")]
  public static void RemoveNotifications() => Registry.LocalMachine.DeleteSubKeyTree(NotificationKey, throwOnMissingSubKey: false);
}
