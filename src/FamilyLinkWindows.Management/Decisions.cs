using FamilyLink.Core;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <param name="Text">What the PC does, or would do, and why.</param>
/// <param name="Key">Only changes when the decision itself does, and not with the wording, such as at midnight.</param>
/// <param name="State">The same for the child's app.</param>
/// <param name="IsCounted">Whether time on the PC counts for the daily limit now.</param>
internal sealed record Decision(string Text, string Key, ChildState State, bool IsCounted)
{
  /// <summary>Whether the account may be used now.</summary>
  public bool IsAllowed => State.IsAllowed;
}

/// <summary>Decides what the PC does for each account. Used by the decider, and by <c>--setup</c> to show the same.</summary>
/// <param name="settings">Where the rules come from, and how long old ones apply.</param>
/// <param name="timeZone">The time zone that the hours apply in.</param>
/// <param name="startedAt">From when on the reader has time to report.</param>
/// <param name="canLock">Whether accounts are really locked where a parent has enabled the rules, which only the installed program does.</param>
internal sealed class Decisions(Settings settings, TimeZoneInfo timeZone, DateTimeOffset startedAt, bool canLock)
{
  /// <summary>Any day that is long gone, so that times are always written in full.</summary>
  private static readonly DateTimeOffset LongAgo = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

  private readonly GracePeriods _periods = settings.GracePeriod.ToPeriods();
  private readonly ScreenTimePolicy _policy = new(timeZone);
  private readonly DecisionText _text = new(new(timeZone), settings.GracePeriod.ToPeriods(), timeZone, canLock);
  private readonly ReaderWatch _watch = new(startedAt, TimeSpan.FromMinutes(settings.GracePeriod.ReaderStartMinutes), TimeSpan.FromMinutes(settings.ReadEveryMinutes));

  /// <summary>Whether the reader has not reported for too long, which only matters when something comes from it.</summary>
  public bool IsSilent(RulesReport? report, DateTimeOffset now) => settings.TakesFromFamilyLink && _watch.IsSilent(report?.At, now);

  /// <param name="assignment">The account to decide for.</param>
  /// <param name="report">What the reader has left.</param>
  /// <param name="now">The time to decide for.</param>
  /// <param name="usage">The used time, or <see langword="null"/> when it is not counted. It does not matter while the rules are disabled.</param>
  public Decision Decide(Assignment assignment, RulesReport? report, DateTimeOffset now, ScreenTimeUsage? usage = null)
  {
    var failure = IsSilent(report, now) ? new(null, "The reader has not reported for too long.") : report?.FindFailure(assignment) ?? report?.General;
    return Decide(assignment, FindRead(assignment, report, now), failure, now, usage);
  }

  /// <summary>The day that the used time belongs to now, and its limit, or <see langword="null"/> when there is none.</summary>
  /// <param name="assignment">The account.</param>
  /// <param name="read">The last known rules of the device that it follows, or <see langword="null"/>.</param>
  /// <param name="now">The time.</param>
  /// <returns>Nothing when the limit comes from Family Link, and was never read, as nobody knows then when the day begins.</returns>
  public (DateOnly Day, TimeSpan? Limit)? FindLimit(Assignment assignment, KnownRules? read, DateTimeOffset now)
  {
    if (assignment.DailyLimit.Source == Source.FamilyLink && read is null)
    {
      return null;
    }
    var rules = RuleSources.Combine(assignment, read, settings.DayBegins, now).Rules;
    return (_policy.LimitDay(rules, now), _policy.DailyLimit(rules, now));
  }

  /// <returns>When the grace period of the account ends or has ended, or <see langword="null"/> when none runs, or it is unlimited.</returns>
  public DateTimeOffset? FindGraceEnd(Assignment assignment, RulesReport? report, DateTimeOffset now) => FindRead(assignment, report, now)?.GraceEnds(_periods);

  /// <summary>Only for an account that takes something from there. For the others, it does not matter how reading goes.</summary>
  private KnownRules? FindRead(Assignment assignment, RulesReport? report, DateTimeOffset now) =>
    assignment.TakesFromFamilyLink && report?.FindKnown(assignment) is { } known ? _watch.Judge(known, report.At, now) : null;

  /// <summary>Decides without a report, from rules that were just read.</summary>
  /// <param name="assignment">The account to decide for.</param>
  /// <param name="read">The rules of the device that it follows, or <see langword="null"/> when they were never read.</param>
  /// <param name="failure">What went wrong at the last read.</param>
  /// <param name="now">The time to decide for.</param>
  /// <param name="usage">The used time, or <see langword="null"/> when it is not counted.</param>
  public Decision Decide(Assignment assignment, KnownRules? read, ReadFailure? failure, DateTimeOffset now, ScreenTimeUsage? usage = null)
  {
    var locks = canLock && assignment.Enabled;
    var known = RuleSources.Combine(assignment, read, settings.DayBegins, now) with { Extra = canLock ? assignment.ExtraTime : null };
    failure = assignment.TakesFromFamilyLink ? failure : null;
    usage = locks ? usage : null;
    string Describe(DateTimeOffset seenFrom, string? problem) => assignment.TakesFromFamilyLink && read is null
      ? $"{_text.Describe(known, now, seenFrom, locks, usage, withUsedTime: seenFrom == now)}. What comes from Family Link does not apply yet, as it was never read.{(problem is null ? "" : $" {problem}")}"
      : this.Describe(known, failure, now, seenFrom, locks, problem, usage);
    return new(
      Describe(now, failure?.Advice),
      Describe(LongAgo, failure is null ? null : failure.Problem?.ToString() ?? failure.Message),
      _text.ToState(known, now, usage),
      IsCounted: known.Rules.BonusEnds(now) is null);
  }

  private string Describe(KnownRules known, ReadFailure? failure, DateTimeOffset now, DateTimeOffset seenFrom, bool locks, string? problem, ScreenTimeUsage? usage)
  {
    var text = _text.Describe(known, now, seenFrom, locks, usage, withUsedTime: seenFrom == now);
    // The family can fail alone, which does not matter for the rules.
    if (failure is null || known.FailingSince is null)
    {
      return $"{text}.";
    }
    var end = known.GraceEnds(_periods);
    var grace = end is null ? "They apply without a time limit"
      : end > now ? $"They apply until {_text.Clock(end.Value, seenFrom)}{(known.ExtraEnds(now) > end ? "" : $", then it {(locks ? "locks" : "would lock")}")}"
      : "Their grace period is over";
    return $"{text}. {problem} The last known rules are from {_text.Clock(known.ReadAt, seenFrom)}. {grace}.";
  }
}
