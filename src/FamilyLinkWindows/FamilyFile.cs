using System.Text.Json;
using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>
/// Keeps the children with their devices in a file, so that <c>--setup</c> can offer them although only the reader can open
/// the Google sign-in.
/// </summary>
internal sealed class FamilyFile(string path)
{
  private const int CurrentVersion = 1;

  private sealed record Saved(int Version, IReadOnlyList<Child> Children);

  /// <exception cref="SettingsException">The file cannot be written.</exception>
  public void Save(IReadOnlyList<Child> children)
  {
    try
    {
      Settings.WriteFile(path, new Saved(CurrentVersion, children));
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The family cannot be saved in {path}: {e.Message}", e);
    }
  }

  /// <returns>The children, or <see langword="null"/> when they were never read. The reader replaces an unusable file.</returns>
  public IReadOnlyList<Child>? Load()
  {
    try
    {
      return File.Exists(path) && JsonSerializer.Deserialize<Saved>(Settings.ReadFile(path), Settings.Format) is { Version: CurrentVersion } saved ? saved.Children : null;
    }
    catch (Exception e) when (e is JsonException or NotSupportedException or IOException or UnauthorizedAccessException)
    {
      return null;
    }
  }

  public void Delete() => File.Delete(path);
}
