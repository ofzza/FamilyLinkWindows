namespace FamilyLinkWindows.Messages;

/// <summary>Decides when the child gets which notification. Has to be asked every second or so.</summary>
public sealed class Warnings
{
  /// <summary>A smaller change of the end is not worth another warning.</summary>
  private static readonly TimeSpan Unnoticed = TimeSpan.FromMinutes(1);

  private DateTimeOffset? _locksAt;
  private TimeSpan? _leftWhenWarned;

  /// <summary>The last of <see cref="WarningTimes.BeforeLock"/> that the child was warned at.</summary>
  private int _warned = int.MaxValue;
  private DateTimeOffset? _reminded;

  /// <returns>The notification to show now, or <see langword="null"/>. There is never more than one.</returns>
  public string? Next(ChildState state, DateTimeOffset now)
  {
    var timeLeft = state.LocksAt - now;
    // With a daily limit, the end moves whenever nobody uses the PC. That gives no more time, so it is no news.
    if (!state.IsAllowed || timeLeft is null || state.LocksAt < _locksAt - Unnoticed || timeLeft > _leftWhenWarned + Unnoticed)
    {
      _warned = int.MaxValue;
      _leftWhenWarned = null;
    }
    _locksAt = state.LocksAt;
    if (state.FailingSince is null)
    {
      _reminded = null;
    }
    if (!state.IsAllowed)
    {
      return null;
    }
    if (state is { LocksAt: { } at, Reason: { } reason } && at > now)
    {
      var left = at - now;
      // Whoever signs in late gets the one that would have come last.
      var due = state.Times.BeforeLock.Where(minutes => left <= TimeSpan.FromMinutes(minutes)).DefaultIfEmpty(int.MaxValue).Min();
      if (due < _warned)
      {
        _warned = due;
        _leftWhenWarned = left;
        return Texts.Warning(left, at, reason, now);
      }
    }
    if (state is { FailingSince: { } since, GraceEnds: not null } && now - since >= TimeSpan.FromMinutes(state.Times.FirstReminder)
      // The warnings already say it by then.
      && _warned == int.MaxValue
      // The clock can also be set back.
      && (_reminded is null || (now - _reminded.Value).Duration() >= TimeSpan.FromMinutes(state.Times.ReminderEvery)))
    {
      _reminded = now;
      return Texts.Reminder(state, now);
    }
    return null;
  }
}
