using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <param name="Text">What the PC would do, and why.</param>
/// <param name="Key">Only changes when the decision itself does, and not with the wording, such as at midnight.</param>
internal sealed record Decision(string Text, string Key);

/// <summary>Decides what the PC would do for each account. Used by the decider, and by <c>--setup</c> to show the same.</summary>
/// <param name="settings">Which restrictions apply, and how long old rules do.</param>
/// <param name="timeZone">The time zone that the hours apply in.</param>
/// <param name="startedAt">From when on the reader has time to report.</param>
internal sealed class Decisions(Settings settings, TimeZoneInfo timeZone, DateTimeOffset startedAt)
{
  /// <summary>Any day that is long gone, so that times are always written in full.</summary>
  private static readonly DateTimeOffset LongAgo = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

  private readonly GracePeriods _periods = settings.GracePeriod.ToPeriods();
  private readonly DecisionText _text = new(new ScreenTimePolicy(timeZone), settings.GracePeriod.ToPeriods(), timeZone);
  private readonly ReaderWatch _watch = new(startedAt, TimeSpan.FromMinutes(settings.GracePeriod.ReaderStartMinutes), TimeSpan.FromMinutes(settings.ReadEveryMinutes));

  public bool IsSilent(RulesReport? report, DateTimeOffset now) => _watch.IsSilent(report?.At, now);

  public Decision Decide(Assignment assignment, RulesReport? report, DateTimeOffset now)
  {
    var known = report?.FindKnown(assignment);
    var failure = IsSilent(report, now) ? new(null, "The reader has not reported for too long.") : report?.FindFailure(assignment) ?? report?.General;
    return Decide(known is null ? null : _watch.Judge(known, report?.At, now), failure, assignment.Enforce, now);
  }

  /// <summary>Decides without a report, from rules that were just read.</summary>
  public Decision Decide(KnownRules? known, ReadFailure? failure, Enforcement enforce, DateTimeOffset now)
  {
    var kind = failure is null ? "" : failure.Problem?.ToString() ?? failure.Message;
    return known is null
      ? new($"nothing is restricted, as the rules were never read.{(failure is null ? "" : $" {failure.Advice}")}", kind)
      : new(Describe(known, failure, enforce, now, now, failure?.Advice), Describe(known, failure, enforce, now, LongAgo, kind));
  }

  private string Describe(KnownRules known, ReadFailure? failure, Enforcement enforce, DateTimeOffset now, DateTimeOffset seenFrom, string? problem)
  {
    var text = _text.Describe(known with { Rules = enforce.Limit(known.Rules) }, now, seenFrom);
    // The family can fail alone, which does not matter for the rules.
    if (failure is null || known.FailingSince is null)
    {
      return $"{text}.";
    }
    var end = known.GraceEnds(_periods);
    var grace = end is null ? "They apply without a time limit"
      : end > now ? $"They apply until {_text.Clock(end.Value, seenFrom)}, then it would lock"
      : "Their grace period is over";
    return $"{text}. {problem} The last known rules are from {_text.Clock(known.ReadAt, seenFrom)}. {grace}.";
  }
}
