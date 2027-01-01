using System.Text.Json;
using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <summary>How a read of the reader went.</summary>
/// <param name="At">When it was.</param>
/// <param name="General">What went wrong apart from the assignments, such as when nobody is set up or signed in yet.</param>
/// <param name="Failures">What went wrong with some of the assignments.</param>
internal sealed record ReadAttempt(DateTimeOffset At, ReadFailure? General, IReadOnlyDictionary<Assignment, ReadFailure> Failures);

/// <summary>The last known rules of one assignment.</summary>
internal sealed record KnownEntry(string AccountId, string ChildId, string DeviceId, KnownRules Known);

/// <summary>What went wrong with one assignment at the last read.</summary>
internal sealed record FailedEntry(string AccountId, string ChildId, string DeviceId, ReadFailure Failure);

/// <summary>What the reader has left, for the other parts of the program.</summary>
/// <param name="At">When the last attempt to read was.</param>
/// <param name="General"><inheritdoc cref="ReadAttempt" path="/param[@name='General']"/></param>
/// <param name="Known">The last known rules, also of assignments that failed.</param>
/// <param name="Failed">What went wrong.</param>
internal sealed record RulesReport(DateTimeOffset At, ReadFailure? General, IReadOnlyList<KnownEntry> Known, IReadOnlyList<FailedEntry> Failed)
{
  /// <summary>Everything that went wrong.</summary>
  public IEnumerable<ReadFailure> AllFailures => Failed.Select(f => f.Failure).Concat(General is null ? [] : [General]);

  /// <returns>The rules, if the assignment still has the same child and device.</returns>
  public KnownRules? FindKnown(Assignment assignment) =>
    Known.FirstOrDefault(e => IsFor(assignment, e.AccountId, e.ChildId, e.DeviceId))?.Known;

  public ReadFailure? FindFailure(Assignment assignment) =>
    Failed.FirstOrDefault(e => IsFor(assignment, e.AccountId, e.ChildId, e.DeviceId))?.Failure;

  /// <summary>
  /// Keeps rules that an earlier report had. A reader that starts with a damaged file, and cannot read Family Link, knows
  /// none any more.
  /// </summary>
  public RulesReport KeepFrom(RulesReport? earlier) => earlier is null ? this : this with
  {
    Known = [.. Known, .. earlier.Known
      .Where(o => !Known.Any(k => IsSame(k.AccountId, o.AccountId)))
      .Select(o => Failed.FirstOrDefault(f => IsSame(f.AccountId, o.AccountId)) is { } failed ? o with { Known = o.Known.Failed(At, failed.Failure.NeedsParent) } : o)],
  };

  private static bool IsFor(Assignment assignment, string accountId, string childId, string deviceId) =>
    IsSame(accountId, assignment.Account.Id) && childId == assignment.Follows?.Child.Id && deviceId == assignment.Follows.Device.Id;

  private static bool IsSame(string accountId, string other) => string.Equals(accountId, other, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Keeps the last known rules in a file, with the start of the grace period, so that starting the program or the PC again
/// changes nothing about either. The file holds ids but no names.
/// </summary>
internal sealed class LastRules(string path)
{
  /// <summary>Has to change when the rules are kept in another form, as an old file would otherwise lose some of them.</summary>
  private const int CurrentVersion = 4;

  private sealed record Saved(int Version, IReadOnlyList<KnownEntry> Entries, SavedAttempt? LastAttempt);

  private sealed record SavedAttempt(DateTimeOffset At, ReadFailure? General, IReadOnlyList<FailedEntry> Failed);

  /// <returns>What the reader has left, or <see langword="null"/> when there is no file yet.</returns>
  /// <exception cref="SettingsException">The file cannot be used. The reader replaces it at its next read.</exception>
  public RulesReport? Read()
  {
    try
    {
      if (!File.Exists(path))
      {
        return null;
      }
      var saved = JsonSerializer.Deserialize<Saved>(Settings.ReadFile(path), Settings.Format);
      return saved?.Version == CurrentVersion
        ? new(saved.LastAttempt?.At ?? DateTimeOffset.MinValue, saved.LastAttempt?.General, saved.Entries, saved.LastAttempt?.Failed ?? [])
        : throw new JsonException("it is from another version of this program.");
    }
    catch (Exception e) when (e is JsonException or NotSupportedException or IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The last known rules in {path} cannot be used: {e.Message}", e);
    }
  }

  /// <returns>The same, but <see langword="null"/> also for a file that cannot be used.</returns>
  public RulesReport? TryRead()
  {
    try
    {
      return Read();
    }
    catch (SettingsException)
    {
      return null;
    }
  }

  /// <summary>Writes what is known, after every attempt to read. That is also the reader's sign of life. Only accounts that follow a device can be in it.</summary>
  /// <exception cref="SettingsException">The file cannot be written.</exception>
  public void Save(IReadOnlyDictionary<Assignment, KnownRules> rules, ReadAttempt attempt)
  {
    try
    {
      Settings.WriteFile(path, new Saved(CurrentVersion,
        [.. rules.Select(r => new KnownEntry(r.Key.Account.Id, r.Key.Follows!.Child.Id, r.Key.Follows.Device.Id, r.Value))],
        new(attempt.At, attempt.General, [.. attempt.Failures.Select(f => new FailedEntry(f.Key.Account.Id, f.Key.Follows!.Child.Id, f.Key.Follows.Device.Id, f.Value))])));
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The last known rules cannot be saved in {path}: {e.Message}", e);
    }
  }
}
