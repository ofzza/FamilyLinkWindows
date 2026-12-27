using System.Text.Json;
using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <summary>How a read of the reader went.</summary>
/// <param name="At">When it was.</param>
/// <param name="General">What went wrong apart from the assignments, such as when nobody is set up or signed in yet.</param>
/// <param name="Failures">What went wrong with some of the assignments.</param>
internal sealed record ReadAttempt(DateTimeOffset At, ReadFailure? General, IReadOnlyDictionary<Assignment, ReadFailure> Failures);

/// <summary>The same as <see cref="ReadAttempt"/>, as somebody else finds it in the file, without the settings of that time.</summary>
internal sealed record LastAttempt(
  DateTimeOffset At, ReadFailure? General, IReadOnlyList<(string ChildId, ReadFailure Failure)> Failures,
  IReadOnlyList<(string ChildId, string DeviceId, ScreenTimeRules Rules)> Rules)
{
  /// <summary>Everything that went wrong.</summary>
  public IEnumerable<ReadFailure> AllFailures => Failures.Select(f => f.Failure).Concat(General is null ? [] : [General]);
}

/// <summary>
/// Keeps the last known rules in a file, with the start of the grace period, so that starting the program or the PC again
/// changes nothing about either. The file holds ids but no names.
/// </summary>
internal sealed class LastRules(string path)
{
  /// <summary>Has to change when the rules are kept in another form, as an old file would otherwise lose some of them.</summary>
  private const int CurrentVersion = 2;

  /// <summary>When nothing else changes, this is how often the time of the last read is written.</summary>
  private static readonly TimeSpan LongestDelay = TimeSpan.FromHours(1);

  private sealed record Saved(int Version, IReadOnlyList<Entry> Entries, SavedAttempt? LastAttempt);

  private sealed record SavedAttempt(DateTimeOffset At, ReadFailure? General, IReadOnlyList<FailedEntry> Failed);

  private sealed record FailedEntry(string AccountId, string ChildId, string DeviceId, ReadFailure Failure);

  private sealed record Entry(string AccountId, string ChildId, string DeviceId, KnownRules Known);

  /// <summary>What is in the file now.</summary>
  private List<Entry> _saved = [];

  /// <returns>The rules of the assignments that still have the same child and device.</returns>
  /// <exception cref="SettingsException">The file cannot be used. Saving replaces it.</exception>
  public Dictionary<Assignment, KnownRules> Load(IReadOnlyList<Assignment> assignments)
  {
    try
    {
      _saved = [.. Read()?.Entries ?? []];
    }
    catch (Exception e) when (IsUnusable(e))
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

  /// <returns>How the last read of the reader went, or <see langword="null"/> when there is nothing usable from it yet.</returns>
  public LastAttempt? FindLastAttempt()
  {
    try
    {
      return Read() is { LastAttempt: { } attempt } saved
        ? new(attempt.At, attempt.General, [.. attempt.Failed.Select(f => (f.ChildId, f.Failure))],
          [.. saved.Entries.Where(e => !attempt.Failed.Any(f => f.AccountId == e.AccountId)).Select(e => (e.ChildId, e.DeviceId, e.Known.Rules))])
        : null;
    }
    // The reader replaces an unusable file at its next read.
    catch (Exception e) when (IsUnusable(e))
    {
      return null;
    }
  }

  /// <summary>Writes the file when that is worth it.</summary>
  /// <param name="rules">The last known rules.</param>
  /// <param name="attempt">
  /// How the read went, which is always worth it. The reader leaves it as a sign of life for the other parts of the program.
  /// </param>
  /// <exception cref="SettingsException">The file cannot be written.</exception>
  public void Save(IReadOnlyDictionary<Assignment, KnownRules> rules, ReadAttempt? attempt = null)
  {
    List<Entry> entries = [.. rules.Select(r => new Entry(r.Key.Account.Id, r.Key.Child.Id, r.Key.FollowedDevice.Id, r.Value))];
    if (attempt is null && !IsWorthSaving(entries))
    {
      return;
    }
    try
    {
      Settings.WriteFile(path, new Saved(CurrentVersion, entries, attempt is null ? null : new(attempt.At, attempt.General,
        [.. attempt.Failures.Select(f => new FailedEntry(f.Key.Account.Id, f.Key.Child.Id, f.Key.FollowedDevice.Id, f.Value))])));
      _saved = entries;
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The last known rules cannot be saved in {path}: {e.Message}", e);
    }
  }

  private Saved? Read()
  {
    if (!File.Exists(path))
    {
      return null;
    }
    var saved = JsonSerializer.Deserialize<Saved>(Settings.ReadFile(path), Settings.Format);
    return saved?.Version == CurrentVersion ? saved : throw new JsonException("it is from another version of this program.");
  }

  private static bool IsUnusable(Exception e) => e is JsonException or NotSupportedException or IOException or UnauthorizedAccessException;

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
