using System.Globalization;
using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <summary>Says in words what the PC would do.</summary>
internal sealed class DecisionText(ScreenTimePolicy policy, TimeZoneInfo timeZone)
{
  // The time on the PC is not counted yet, so the daily limit is shown on its own.
  private static readonly ScreenTimeUsage NotCounted = new(TimeSpan.Zero);
  private const int MostSteps = 20;

  /// <returns>The text, and when it stops being right if nothing else changes.</returns>
  public (string Text, DateTimeOffset? Until) Describe(ScreenTimeRules rules, DateTimeOffset now)
  {
    var withoutLimit = rules with { DailyLimits = new Dictionary<DayOfWeek, int>(), DailyLimitChanges = new Dictionary<DateOnly, int>() };
    var decision = policy.Evaluate(withoutLimit, NotCounted, now);
    var limit = policy.DailyLimit(rules, now) is { } time ? $". Daily limit of {time.TotalMinutes:0} minutes, which is not applied yet" : "";
    return ((decision.Allowed ? Allowed(withoutLimit, decision, now) : $"would lock: {Reason(decision, now)}") + limit, decision.Until);
  }

  private string Allowed(ScreenTimeRules rules, AccessDecision decision, DateTimeOffset now)
  {
    var text = decision.Reason == AccessReason.BonusTime ? "allowed, with bonus time" : "allowed";
    // The end of bonus time only matters when a restriction follows.
    for (var step = 0; step < MostSteps && decision is { Allowed: true, Until: { } until }; step++)
    {
      decision = policy.Evaluate(rules, NotCounted, until);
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
    AccessReason.Bedtime => $"bedtime until {Clock(decision.Until!.Value, now)}",
    AccessReason.SchoolTime => $"school time until {Clock(decision.Until!.Value, now)}",
    _ => throw new InvalidOperationException($"{decision.Reason} is not a reason to lock here."),
  };

  /// <summary>Names the day only when it is not clear.</summary>
  private string Clock(DateTimeOffset moment, DateTimeOffset now)
  {
    var local = TimeZoneInfo.ConvertTime(moment, timeZone);
    return local.ToString(moment - now < TimeSpan.FromHours(24) ? "HH:mm" : "dddd HH:mm", CultureInfo.InvariantCulture);
  }
}
