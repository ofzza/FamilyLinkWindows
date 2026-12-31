namespace FamilyLink.Core;

public enum AccessReason { NoRestriction, ExtraTime, BonusTime, LockedByParent, Bedtime, SchoolTime, DailyLimitReached, RulesTooOld }

/// <param name="Until">When this decision ends if nothing else changes; null if it has no known end.</param>
public sealed record AccessDecision(bool Allowed, AccessReason Reason, DateTimeOffset? Until);

/// <param name="Used">Screen time used in the current limit day.</param>
/// <param name="LimitReachedAt">When the daily limit was reached, if it was.</param>
public sealed record ScreenTimeUsage(TimeSpan Used, DateTimeOffset? LimitReachedAt = null);

/// <summary>Decides whether the device may be used at a given moment, and until when.</summary>
public sealed class ScreenTimePolicy(TimeZoneInfo timeZone)
{
  private const int DaysAhead = 7;

  private sealed record Occurrence(ScheduleKind Kind, DateTimeOffset Start, DateTimeOffset End);

  /// <summary>The date whose daily limit applies, which lags the calendar until the reset time.</summary>
  public DateOnly LimitDay(ScreenTimeRules rules, DateTimeOffset now)
  {
    var local = TimeZoneInfo.ConvertTime(now, timeZone);
    var date = DateOnly.FromDateTime(local.DateTime);
    return TimeOnly.FromDateTime(local.DateTime) < rules.LimitResetsAt ? date.AddDays(-1) : date;
  }

  /// <summary>When the day of <see cref="LimitDay"/> has begun.</summary>
  public DateTimeOffset LimitDayStart(ScreenTimeRules rules, DateTimeOffset now) => Instant(LimitDay(rules, now), rules.LimitResetsAt);

  /// <summary>The daily limit that applies now, or <see langword="null"/> when there is none.</summary>
  public TimeSpan? DailyLimit(ScreenTimeRules rules, DateTimeOffset now) => LimitOn(rules, LimitDay(rules, now));

  /// <summary>
  /// How much of the daily limit is left, or <see langword="null"/> when there is none, or a parent has lifted it after it
  /// was reached.
  /// </summary>
  public TimeSpan? TimeLeft(ScreenTimeRules rules, ScreenTimeUsage usage, DateTimeOffset now) =>
    DailyLimit(rules, now) is not { } limit || usage.LimitReachedAt <= (rules.Action as ParentAction.Unlock)?.At ? null
    : usage.Used < limit ? limit - usage.Used
    : TimeSpan.Zero;

  /// <summary>
  /// Decides for rules that may be old: they apply until their grace period ends, and then nothing is allowed until
  /// they can be read again. Extra time overrules all of that.
  /// </summary>
  public AccessDecision Evaluate(KnownRules known, GracePeriods periods, ScreenTimeUsage usage, DateTimeOffset now)
  {
    if (known.ExtraEnds(now) is { } extraEnds)
    {
      return new(true, AccessReason.ExtraTime, extraEnds);
    }
    var end = known.GraceEnds(periods);
    if (end <= now)
    {
      return new(false, AccessReason.RulesTooOld, null);
    }
    var decision = Evaluate(known.Rules, usage, now);
    if (end is null || decision.Until <= end)
    {
      return decision;
    }
    // What is locked by then stays locked.
    return decision with { Until = decision.Allowed ? end : null };
  }

  public AccessDecision Evaluate(ScreenTimeRules rules, ScreenTimeUsage usage, DateTimeOffset now)
  {
    if (rules.Action is ParentAction.Lock)
    {
      return new(false, AccessReason.LockedByParent, null);
    }
    if (rules.BonusEnds(now) is { } bonusEnds)
    {
      return new(true, AccessReason.BonusTime, bonusEnds);
    }

    var unlockedAt = (rules.Action as ParentAction.Unlock)?.At;
    var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);
    // Yesterday's entries can still be running past midnight.
    var schedule = Enumerable.Range(-1, DaysAhead + 2)
      .SelectMany(offset => OccurrencesOn(rules, today.AddDays(offset)))
      .Where(o => o.End > now && !(o.Start <= unlockedAt && unlockedAt < o.End))
      .ToList();

    if (schedule.Where(o => o.Start <= now).MaxBy(o => o.End) is { } running)
    {
      return new(false, running.Kind == ScheduleKind.Bedtime ? AccessReason.Bedtime : AccessReason.SchoolTime, running.End);
    }

    var limitDay = LimitDay(rules, now);
    var reset = Instant(limitDay.AddDays(1), rules.LimitResetsAt);
    // Without any time on the next day, it locks as soon as that begins.
    DateTimeOffset? limitEnds = LimitOn(rules, limitDay.AddDays(1)) == TimeSpan.Zero ? reset : null;
    if (TimeLeft(rules, usage, now) is { } remaining)
    {
      if (remaining <= TimeSpan.Zero)
      {
        return new(false, AccessReason.DailyLimitReached, reset);
      }
      // Time left beyond the reset never runs out today.
      limitEnds = now + remaining < reset ? now + remaining : limitEnds;
    }

    DateTimeOffset? nextWindow = schedule.Count > 0 ? schedule.Min(o => o.Start) : null;
    var until = nextWindow is null || limitEnds < nextWindow ? limitEnds : nextWindow;
    return new(true, AccessReason.NoRestriction, until);
  }

  private static TimeSpan? LimitOn(ScreenTimeRules rules, DateOnly date) =>
    rules.DailyLimitChanges.TryGetValue(date, out var changed) ? changed is { } minutes ? TimeSpan.FromMinutes(minutes) : null
    : rules.DailyLimits.TryGetValue(date.DayOfWeek, out var weekly) ? TimeSpan.FromMinutes(weekly)
    : null;

  private IEnumerable<Occurrence> OccurrencesOn(ScreenTimeRules rules, DateOnly date)
  {
    foreach (var kind in Enum.GetValues<ScheduleKind>())
    {
      var change = rules.ScheduleChanges.LastOrDefault(c => c.Kind == kind && c.Date == date);
      if (!(change?.On ?? (kind == ScheduleKind.Bedtime ? rules.BedtimeOn : rules.SchoolTimeOn)))
      {
        continue;
      }
      if (change is { Start: { } start, End: { } end })
      {
        yield return Between(kind, date, start, end);
        continue;
      }
      // A schedule switched on for one date also applies on a weekday that is normally off.
      foreach (var window in rules.Windows.Where(w => w.Kind == kind && w.Day == date.DayOfWeek && (w.Enabled || change is not null)))
      {
        yield return Between(kind, date, window.Start, window.End);
      }
    }
  }

  private Occurrence Between(ScheduleKind kind, DateOnly date, TimeOnly start, TimeOnly end) =>
    new(kind, Instant(date, start), Instant(end <= start ? date.AddDays(1) : date, end));

  private DateTimeOffset Instant(DateOnly date, TimeOnly time)
  {
    var local = date.ToDateTime(time);
    // Clock times skipped by the change to summer time move to the first hour that exists.
    while (timeZone.IsInvalidTime(local))
    {
      local = local.AddHours(1);
    }
    return new(local, timeZone.GetUtcOffset(local));
  }
}
