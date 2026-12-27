using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>
/// Where the program keeps the settings and the Google sign-in when it runs by hand. Only one copy of the program can use
/// it at a time, as two browsers cannot share a sign-in.
/// </summary>
internal sealed class DataDirectory : IDisposable
{
  private readonly string _path;
  private readonly FileStream _inUse;

  private DataDirectory(string path, FileStream inUse)
  {
    _path = path;
    _inUse = inUse;
  }

  /// <summary>
  /// Belongs to the parent's Windows account, and other standard accounts cannot read it. The current directory could be
  /// one that is shared or synchronised.
  /// </summary>
  public static string ByHand => Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "FamilyLinkWindows");

  public string SettingsFile => Path.Combine(_path, "settings.json");

  public string LastRulesFile => Path.Combine(_path, "last-rules.json");

  /// <summary>One browser cannot read the profile of another.</summary>
  public string BrowserProfile(BrowserKind browser) => Path.Combine(_path, $"browser-{browser.ToString().ToLowerInvariant()}");

  /// <exception cref="SettingsException">The directory cannot be used, or another copy of the program uses it.</exception>
  public static DataDirectory Open(string path)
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
      return new(path, new FileStream(Path.Combine(path, "in-use"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException("This program is already running, or --setup is still open. End that first.", e);
    }
  }

  public void Dispose() => _inUse.Dispose();
}
