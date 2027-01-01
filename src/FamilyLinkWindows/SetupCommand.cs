using System.Diagnostics;
using System.Runtime.Versioning;
using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>Runs <c>--setup</c>: for the installed reader when there is one, and otherwise for what runs by hand.</summary>
[SupportedOSPlatform("windows")]
internal static class SetupCommand
{
  public static async Task<int> RunAsync()
  {
    try
    {
      return await (WindowsReaderService.IsInstalled ? RunInstalledAsync() : RunByHandAsync()) ? 0 : 1;
    }
    catch (SettingsException e)
    {
      Console.Error.WriteLine(e.Message);
      return 1;
    }
  }

  private static async Task<bool> RunByHandAsync()
  {
    using var data = DataDirectory.Open(DataDirectory.ByHand);
    return await AskAsync(Settings.Load(data.SettingsFile), settings => ProgramSetup.CreateReader(settings, data), change => Settings.Change(data.SettingsFile, change), () => SignOut(data));
  }

  /// <summary>The installed program does this in its own way, as the sign-in belongs to another user there.</summary>
  private static void SignOut(DataDirectory data)
  {
    try
    {
      foreach (var browser in Enum.GetValues<BrowserKind>())
      {
        DataDirectory.DeleteDirectory(data.BrowserProfile(browser));
      }
      new FamilyFile(data.FamilyFile).Delete();
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The Google sign-in could not be deleted: {e.Message}", e);
    }
  }

  private static async Task<bool> RunInstalledAsync()
  {
    if (!Environment.IsPrivilegedProcess)
    {
      throw new SettingsException("The program is installed, so --setup needs administrator rights. Open a terminal as administrator and try again. Nothing was changed.");
    }
    var directories = await Installation.FindDirectoriesAsync()
      ?? throw new SettingsException("The directories of the installed program cannot be found. Use --install to create them again.");
    using var data = DataDirectory.OfReader(directories.WorkingDirectory, directories.SharedDirectory);
    var settings = Settings.Load(data.SettingsFile);
    // The file can also be changed by hand while --setup is open.
    var service = new WindowsReaderService(() => Settings.Load(data.SettingsFile).Browser, data);
    await using var reader = new InstalledReader(data, service, new WindowsReaderUser(), TimeProvider.System);
    Console.WriteLine("This sets up the installed program.");
    if (reader.EnsureRunning() is { } problem)
    {
      Console.WriteLine(problem);
    }
    return await AskAsync(settings, _ => reader, reader.Change, reader.SignOut, reader);
  }

  private static async Task<bool> AskAsync(Settings settings, Func<Settings, IFamilyLinkReader> open, Func<Func<Settings, Settings>, Settings> change, Action signOut, IInstalledProgram? installed = null)
  {
    // Windows shows nothing of what runs in session 0, which is also where SSH puts its commands.
    using var process = Process.GetCurrentProcess();
    var pc = new ThisPc(process.SessionId != 0, TimeZoneInfo.Local, TimeZoneInfo.GetSystemTimeZones(), [.. Enum.GetValues<BrowserKind>().Where(b => Browser.Find(b) is not null)], SessionUser.FindId());
    var setup = new Setup(open, new WindowsAccounts(), change, signOut, pc, TimeProvider.System, new(Console.In, Console.Out), installed);
    return await setup.RunAsync(settings, CancellationToken.None);
  }
}
