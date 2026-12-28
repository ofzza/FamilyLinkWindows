namespace FamilyLinkWindows.Messages;

/// <summary>Decides when the child gets which notification. Has to be asked every second or so.</summary>
public sealed class Warnings
{
  private DateTimeOffset? _locksAt;

  /// <summary>The last of <see cref="WarningTimes.BeforeLock"/> that the child was warned at.</summary>
  private int _warned = int.MaxValue;
  private DateTimeOffset? _reminded;

  /// <returns>The notification to show now, or <see langword="null"/>. There is never more than one.</returns>
  public string? Next(ChildState state, DateTimeOffset now)
  {
    if (state.LocksAt != _locksAt || !state.IsAllowed)
    {
      _locksAt = state.LocksAt;
      _warned = int.MaxValue;
    }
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
      return Texts.Problem(state, now);
    }
    return null;
  }
}
