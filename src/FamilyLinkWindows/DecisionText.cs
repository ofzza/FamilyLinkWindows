using System.Globalization;
using FamilyLink.Core;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>Says in words what the PC does, or would do.</summary>
/// <param name="policy">Decides.</param>
/// <param name="periods">How long old rules apply.</param>
/// <param name="timeZone">The time zone that the hours apply in.</param>
/// <param name="canLock">Whether this is about the installed program, which counts the time while the rules are enabled.</param>
internal sealed class DecisionText(ScreenTimePolicy policy, GracePeriods periods, TimeZoneInfo timeZone, bool canLock = false)
{
  private static readonly ScreenTimeUsage NotCounted = new(TimeSpan.Zero);
  private const int MostSteps = 20;

  /// <param name="known">The rules that decide.</param>
  /// <param name="now">The time to decide for.</param>
  /// <param name="seenFrom">The time that days are named from, which is normally the same.</param>
  /// <param name="locks">Whether the account is really locked.</param>
  /// <param name="usage">The used time, or <see langword="null"/> when it is not counted. The daily limit is only shown then.</param>
  /// <param name="withUsedTime">Whether to say how much is used today, which changes all the time.</param>
  public string Describe(KnownRules known, DateTimeOffset now, DateTimeOffset seenFrom, bool locks = false, ScreenTimeUsage? usage = null, bool withUsedTime = true)
  {
    var decision = Evaluate(known, usage, now);
    var text = decision.Allowed ? Allowed(known, usage, decision, now, seenFrom) : Locked(Reason(decision, seenFrom), locks);
    if (decision.Reason != AccessReason.RulesTooOld && policy.DailyLimit(known.Rules, now) is { } limit)
    {
      text += usage is null ? $". Daily limit of {limit.TotalMinutes:0} minutes, which only {(canLock ? "counts while the rules are enabled" : "the installed program applies")}"
        : policy.TimeLeft(known.Rules, usage, now) is null ? $". Daily limit of {limit.TotalMinutes:0} minutes, which a parent has lifted for today"
        : withUsedTime ? $". {Math.Floor(usage.Used.TotalMinutes):0} of {limit.TotalMinutes:0} minutes are used today"
        : $". Daily limit of {limit.TotalMinutes:0} minutes";
    }
    return text;
  }

  /// <summary>The same decision for the child's app, which has words of its own.</summary>
  public ChildState ToState(KnownRules known, DateTimeOffset now, ScreenTimeUsage? usage = null)
  {
    var decision = Evaluate(known, usage, now);
    var next = decision.Allowed ? FindNextLock(known, usage, decision, now) : null;
    var extraEnds = known.ExtraEnds(now);
    var graceEnds = known.GraceEnds(periods);
    DateTimeOffset? Local(DateTimeOffset? moment) => moment is { } m ? TimeZoneInfo.ConvertTime(m, timeZone) : null;
    return new(decision.Allowed, Local(next?.At), decision.Allowed ? ToReason(next?.Decision) : ToReason(decision), Local(known.FailingSince), Local(graceEnds < extraEnds ? extraEnds : graceEnds))
    {
      MinutesLeft = usage is not null && policy.TimeLeft(known.Rules, usage, now) is { } left ? (int)Math.Ceiling(left.TotalMinutes) : null,
      BonusEnds = decision.Reason == AccessReason.BonusTime ? Local(decision.Until) : null,
      ExtraEnds = Local(extraEnds),
    };
  }

  private AccessDecision Evaluate(KnownRules known, ScreenTimeUsage? usage, DateTimeOffset now) =>
    policy.Evaluate(usage is null ? WithoutLimit(known) : known, periods, usage ?? NotCounted, now);

  private static LockReason? ToReason(AccessDecision? decision) => decision?.Reason switch
  {
    null => null,
    AccessReason.LockedByParent => LockReason.Parent,
    AccessReason.Bedtime => LockReason.Bedtime,
    AccessReason.SchoolTime => LockReason.SchoolTime,
    AccessReason.DailyLimitReached => LockReason.DailyLimit,
    AccessReason.RulesTooOld => LockReason.RulesTooOld,
    _ => throw new InvalidOperationException($"{decision.Reason} is not a reason to lock here."),
  };

  /// <summary>The end of bonus time, for example, only matters when a restriction follows.</summary>
  private (DateTimeOffset At, AccessDecision Decision)? FindNextLock(KnownRules known, ScreenTimeUsage? usage, AccessDecision decision, DateTimeOffset now)
  {
    for (var step = 0; step < MostSteps && decision is { Allowed: true, Until: { } until }; step++)
    {
      if (usage is not null)
      {
        // As if the PC was in use all the time until then. Another day can begin meanwhile, and bonus time does not count.
        DateTimeOffset[] starts = [now, policy.LimitDayStart(known.Rules, until), known.Rules.BonusEnds(now) ?? now];
        var before = policy.LimitDay(known.Rules, until) == policy.LimitDay(known.Rules, now) ? usage : NotCounted;
        usage = before with { Used = before.Used + (until > starts.Max() ? until - starts.Max() : TimeSpan.Zero) };
      }
      now = until;
      decision = Evaluate(known, usage, now);
      if (!decision.Allowed)
      {
        return (now, decision);
      }
    }
    return null;
  }

  private static KnownRules WithoutLimit(KnownRules known) => known with
  {
    Rules = known.Rules with { DailyLimits = new Dictionary<DayOfWeek, int>(), DailyLimitChanges = new Dictionary<DateOnly, int?>() },
  };

  /// <summary>Some reasons already say that it is locked.</summary>
  private static string Locked(string reason, bool locks) =>
    !locks ? $"would lock: {reason}" : reason.StartsWith("locked", StringComparison.Ordinal) ? reason : $"locked: {reason}";

  /// <summary>Leaves out the day only for today and the coming morning, when nobody would take it for another day.</summary>
  public string Clock(DateTimeOffset moment, DateTimeOffset now) => Clock(moment, now, timeZone);

  /// <inheritdoc cref="Clock(DateTimeOffset, DateTimeOffset)"/>
  public static string Clock(DateTimeOffset moment, DateTimeOffset now, TimeZoneInfo timeZone)
  {
    var local = TimeZoneInfo.ConvertTime(moment, timeZone);
    var days = (local.Date - TimeZoneInfo.ConvertTime(now, timeZone).Date).Days;
    var format = days == 0 || days == 1 && local.Hour < 12 && moment - now < TimeSpan.FromHours(18) ? "HH:mm" : Math.Abs(days) < 7 ? "dddd HH:mm" : "d MMMM yyyy HH:mm";
    return local.ToString(format, CultureInfo.InvariantCulture);
  }

  private string Allowed(KnownRules known, ScreenTimeUsage? usage, AccessDecision decision, DateTimeOffset now, DateTimeOffset seenFrom)
  {
    var next = FindNextLock(known, usage, decision, now);
    if (decision.Reason != AccessReason.ExtraTime)
    {
      return Allowed(next, decision, decision.Reason == AccessReason.BonusTime ? "allowed, with bonus time" : "allowed", now, seenFrom);
    }
    // It can end while nothing else locks, and the next lock is much later.
    return next?.At == decision.Until ? Allowed(next, decision, "allowed, with extra time", now, seenFrom)
      : $"{Allowed(next, decision with { Reason = AccessReason.NoRestriction }, "allowed", now, seenFrom)}. Extra time until {Clock(decision.Until!.Value, seenFrom)}";
  }

  private string Allowed((DateTimeOffset At, AccessDecision Decision)? nextLock, AccessDecision decision, string text, DateTimeOffset now, DateTimeOffset seenFrom)
  {
    var hasEnd = decision.Reason is AccessReason.BonusTime or AccessReason.ExtraTime;
    return nextLock is not var (at, next) ? $"{text}, and nothing is planned"
      // Without the hour, which moves whenever nobody uses the PC. The end of bonus time and extra time does not.
      : next.Reason == AccessReason.DailyLimitReached && !hasEnd ? $"{text} until the time for today is used up"
      : next.Reason == AccessReason.DailyLimitReached && at != decision.Until ? $"{text} until {Clock(decision.Until!.Value, seenFrom)}, then until the time for today is used up"
      // The end of the restriction is named as seen from its beginning.
      : $"{text} until {Clock(at, seenFrom)}, then {Reason(next, seenFrom == now ? at : seenFrom)}";
  }

  private string Reason(AccessDecision decision, DateTimeOffset now) => decision.Reason switch
  {
    AccessReason.LockedByParent => "locked by a parent, until a parent unlocks it",
    AccessReason.Bedtime => "bedtime" + Until(decision, now),
    AccessReason.SchoolTime => "school time" + Until(decision, now),
    AccessReason.DailyLimitReached => "the time for today is used up," + Until(decision, now),
    AccessReason.RulesTooOld => "locked until the rules can be read again",
    _ => throw new InvalidOperationException($"{decision.Reason} is not a reason to lock here."),
  };

  /// <summary>Without an end when the grace period is over before that, as it stays locked then.</summary>
  private string Until(AccessDecision decision, DateTimeOffset now) => decision.Until is { } until ? $" until {Clock(until, now)}" : "";
}
