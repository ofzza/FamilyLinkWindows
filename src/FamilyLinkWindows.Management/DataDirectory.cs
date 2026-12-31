using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>
/// Where the program keeps the settings and the Google sign-in. Only one copy of the program can work in it at a time, as
/// two browsers cannot share a sign-in.
/// </summary>
internal sealed class DataDirectory : IDisposable
{
  private readonly string _path;
  private readonly string _settingsPath;
  private readonly FileStream? _inUse;

  private DataDirectory(string path, string settingsPath, FileStream? inUse)
  {
    _path = path;
    _settingsPath = settingsPath;
    _inUse = inUse;
  }

  /// <summary>
  /// Belongs to the parent's Windows account, and other standard accounts cannot read it. The current directory could be
  /// one that is shared or synchronised.
  /// </summary>
  public static string ByHand => Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "FamilyLinkWindows");

  public string SettingsFile => Path.Combine(_settingsPath, "settings.json");

  public string LastRulesFile => Path.Combine(_path, "last-rules.json");

  /// <summary>What the decider has to remember, such as the used time.</summary>
  public string DeciderFile => Path.Combine(_path, "decider.json");

  /// <summary>Who is in the family, for <c>--setup</c>, as only the reader can open the sign-in.</summary>
  public string FamilyFile => Path.Combine(_path, "family.json");

  /// <summary>One browser cannot read the profile of another.</summary>
  public string BrowserProfile(BrowserKind browser) => Path.Combine(_path, $"browser-{browser.ToString().ToLowerInvariant()}");

  /// <param name="path">Where to work.</param>
  /// <param name="settingsPath">Where the settings are, or <see langword="null"/> when they are in the same directory.</param>
  /// <exception cref="SettingsException">The directory cannot be used, or another copy of the program uses it.</exception>
  public static DataDirectory Open(string path, string? settingsPath = null)
  {
    try
    {
      Directory.CreateDirectory(path);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The directory {path} cannot be used: {e.Message}", e);
    }
    try
    {
      // Windows releases it when the program ends, however that happens.
      return new(path, settingsPath ?? path, new FileStream(Path.Combine(path, "in-use"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException("This program is already running, or --setup is still open. End that first.", e);
    }
  }

  /// <summary>The directory of the installed reader, which goes on working in it.</summary>
  public static DataDirectory OfReader(string path, string settingsPath) => new(path, settingsPath, null);

  /// <summary>Deletes everything of the browser and the family, but not the settings.</summary>
  public static void DeleteContent(string path)
  {
    foreach (var directory in Directory.GetDirectories(path))
    {
      DeleteDirectory(directory);
    }
    foreach (var file in Directory.GetFiles(path))
    {
      Retry(() => File.Delete(file));
    }
  }

  public static void DeleteDirectory(string path) => Retry(() =>
  {
    if (Directory.Exists(path))
    {
      Directory.Delete(path, recursive: true);
    }
  });

  /// <summary>Windows keeps files in use for a moment after their program has ended.</summary>
  private static void Retry(Action delete)
  {
    for (var attempt = 1; ; attempt++)
    {
      try
      {
        delete();
        return;
      }
      catch (Exception e) when (attempt < 10 && e is (IOException or UnauthorizedAccessException))
      {
        Thread.Sleep(300);
      }
    }
  }

  public void Dispose() => _inUse?.Dispose();
}
