using System.Globalization;
using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <summary>Says in words what the PC does, or would do.</summary>
internal sealed class DecisionText(ScreenTimePolicy policy, GracePeriods periods, TimeZoneInfo timeZone)
{
  // The time on the PC is not counted yet, so the daily limit is shown on its own.
  private static readonly ScreenTimeUsage NotCounted = new(TimeSpan.Zero);
  private const int MostSteps = 20;

  /// <param name="known">The rules that decide.</param>
  /// <param name="now">The time to decide for.</param>
  /// <param name="seenFrom">The time that days are named from, which is normally the same.</param>
  /// <param name="locks">Whether the account is really locked.</param>
  public string Describe(KnownRules known, DateTimeOffset now, DateTimeOffset seenFrom, bool locks = false)
  {
    var withoutLimit = WithoutLimit(known);
    var decision = policy.Evaluate(withoutLimit, periods, NotCounted, now);
    var text = decision.Allowed ? Allowed(withoutLimit, decision, seenFrom) : Locked(Reason(decision, seenFrom), locks);
    if (decision.Reason != AccessReason.RulesTooOld && policy.DailyLimit(known.Rules, now) is { } limit)
    {
      text += $". Daily limit of {limit.TotalMinutes:0} minutes, which is not applied yet";
    }
    return text;
  }

  public bool IsAllowed(KnownRules known, DateTimeOffset now) => policy.Evaluate(WithoutLimit(known), periods, NotCounted, now).Allowed;

  private static KnownRules WithoutLimit(KnownRules known) => known with
  {
    Rules = known.Rules with { DailyLimits = new Dictionary<DayOfWeek, int>(), DailyLimitChanges = new Dictionary<DateOnly, int>() },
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
    var format = days == 0 || days == 1 && local.Hour < 12 ? "HH:mm" : Math.Abs(days) < 7 ? "dddd HH:mm" : "d MMMM yyyy HH:mm";
    return local.ToString(format, CultureInfo.InvariantCulture);
  }

  private string Allowed(KnownRules known, AccessDecision decision, DateTimeOffset now)
  {
    var text = decision.Reason == AccessReason.BonusTime ? "allowed, with bonus time" : "allowed";
    // The end of bonus time only matters when a restriction follows.
    for (var step = 0; step < MostSteps && decision is { Allowed: true, Until: { } until }; step++)
    {
      decision = policy.Evaluate(known, periods, NotCounted, until);
      if (!decision.Allowed)
      {
        return $"{text} until {Clock(until, now)}, then {Reason(decision, now)}";
      }
    }
    return $"{text}, and nothing is planned";
  }

  private string Reason(AccessDecision decision, DateTimeOffset now) => decision.Reason switch
  {
    AccessReason.LockedByParent => "locked by a parent, until a parent unlocks it",
    AccessReason.Bedtime => "bedtime" + Until(decision, now),
    AccessReason.SchoolTime => "school time" + Until(decision, now),
    AccessReason.RulesTooOld => "locked until the rules can be read again",
    _ => throw new InvalidOperationException($"{decision.Reason} is not a reason to lock here."),
  };

  /// <summary>Without an end when the grace period is over before that, as it stays locked then.</summary>
  private string Until(AccessDecision decision, DateTimeOffset now) => decision.Until is { } until ? $" until {Clock(until, now)}" : "";
}
