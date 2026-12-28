namespace FamilyLinkWindows.Messages;

/// <summary>When the child is told something. A parent can change it in the settings.</summary>
/// <param name="BeforeLock">How many minutes before a lock to warn, in any order. Empty for never.</param>
/// <param name="FirstReminder">After how many minutes without the rules to ask for a parent. A short outage solves itself.</param>
/// <param name="ReminderEvery">How many minutes later to ask again.</param>
public sealed record WarningTimes(IReadOnlyList<int> BeforeLock, int FirstReminder, int ReminderEvery)
{
  public static WarningTimes Default { get; } = new([15, 5, 1], 30, 60);

  /// <summary>Lists are otherwise only equal to themselves, and an unchanged state would be sent again and again.</summary>
  public bool Equals(WarningTimes? other) =>
    other is not null && BeforeLock.SequenceEqual(other.BeforeLock) && FirstReminder == other.FirstReminder && ReminderEvery == other.ReminderEvery;

  public override int GetHashCode() => HashCode.Combine(BeforeLock.Count, FirstReminder, ReminderEvery);
}
