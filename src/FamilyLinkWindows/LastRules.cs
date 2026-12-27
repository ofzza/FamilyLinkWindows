using System.Text.Json;
using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <summary>
/// Keeps the last known rules in a file, with the start of the grace period, so that starting the program or the PC again
/// changes nothing about either. The file holds ids but no names.
/// </summary>
internal sealed class LastRules(string path)
{
  /// <summary>Has to change when the rules are kept in another form, as an old file would otherwise lose some of them.</summary>
  private const int CurrentVersion = 1;

  /// <summary>When nothing else changes, this is how often the time of the last read is written.</summary>
  private static readonly TimeSpan LongestDelay = TimeSpan.FromHours(1);

  private sealed record Saved(int Version, IReadOnlyList<Entry> Entries);

  private sealed record Entry(string AccountId, string ChildId, string DeviceId, KnownRules Known);

  /// <summary>What is in the file now.</summary>
  private List<Entry> _saved = [];

  /// <returns>The rules of the assignments that still have the same child and device.</returns>
  /// <exception cref="SettingsException">The file cannot be used. Saving replaces it.</exception>
  public Dictionary<Assignment, KnownRules> Load(IReadOnlyList<Assignment> assignments)
  {
    try
    {
      if (!File.Exists(path))
      {
        return [];
      }
      var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(path), Settings.Format);
      if (saved?.Version != CurrentVersion)
      {
        throw new JsonException("it is from another version of this program.");
      }
      _saved = [.. saved.Entries];
    }
    catch (Exception e) when (e is JsonException or NotSupportedException or IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The last known rules in {path} cannot be used: {e.Message}", e);
    }
    var result = new Dictionary<Assignment, KnownRules>();
    foreach (var assignment in assignments)
    {
      if (_saved.Find(e => IsFor(e, assignment)) is { } entry)
      {
        result[assignment] = entry.Known;
      }
    }
    return result;
  }

  /// <summary>Writes the file when that is worth it.</summary>
  /// <exception cref="SettingsException">The file cannot be written.</exception>
  public void Save(IReadOnlyDictionary<Assignment, KnownRules> rules)
  {
    List<Entry> entries = [.. rules.Select(r => new Entry(r.Key.Account.Id, r.Key.Child.Id, r.Key.FollowedDevice.Id, r.Value))];
    if (!IsWorthSaving(entries))
    {
      return;
    }
    try
    {
      Settings.WriteFile(path, new Saved(CurrentVersion, entries));
      _saved = entries;
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The last known rules cannot be saved in {path}: {e.Message}", e);
    }
  }

  private bool IsWorthSaving(List<Entry> entries) =>
    entries.Count != _saved.Count
    || entries.Zip(_saved).Any(p => p.First.Known.ReadAt - p.Second.Known.ReadAt >= LongestDelay || WithoutTime(p.First) != WithoutTime(p.Second));

  /// <summary>Compared as text, as records with lists in them are only equal when they are the same object.</summary>
  private static string WithoutTime(Entry entry) =>
    JsonSerializer.Serialize(entry with { Known = entry.Known with { ReadAt = default } }, Settings.Format);

  private static bool IsFor(Entry entry, Assignment assignment) =>
    string.Equals(entry.AccountId, assignment.Account.Id, StringComparison.OrdinalIgnoreCase)
    && entry.ChildId == assignment.Child.Id && entry.DeviceId == assignment.FollowedDevice.Id;
}
