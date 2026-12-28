using FamilyLink.Core;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <param name="Text">What the PC does, or would do, and why.</param>
/// <param name="Key">Only changes when the decision itself does, and not with the wording, such as at midnight.</param>
/// <param name="State">The same for the child's app.</param>
internal sealed record Decision(string Text, string Key, ChildState State)
{
  /// <summary>Whether the account may be used now.</summary>
  public bool IsAllowed => State.IsAllowed;
}

/// <summary>Decides what the PC does for each account. Used by the decider, and by <c>--setup</c> to show the same.</summary>
/// <param name="settings">Which restrictions apply, and how long old rules do.</param>
/// <param name="timeZone">The time zone that the hours apply in.</param>
/// <param name="startedAt">From when on the reader has time to report.</param>
/// <param name="canLock">Whether accounts are really locked where a parent has switched that on, which only the installed program does.</param>
internal sealed class Decisions(Settings settings, TimeZoneInfo timeZone, DateTimeOffset startedAt, bool canLock)
{
  /// <summary>Any day that is long gone, so that times are always written in full.</summary>
  private static readonly DateTimeOffset LongAgo = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

  private readonly GracePeriods _periods = settings.GracePeriod.ToPeriods();
  private readonly DecisionText _text = new(new ScreenTimePolicy(timeZone), settings.GracePeriod.ToPeriods(), timeZone);
  private readonly ReaderWatch _watch = new(startedAt, TimeSpan.FromMinutes(settings.GracePeriod.ReaderStartMinutes), TimeSpan.FromMinutes(settings.ReadEveryMinutes));

  public bool IsSilent(RulesReport? report, DateTimeOffset now) => _watch.IsSilent(report?.At, now);

  public Decision Decide(Assignment assignment, RulesReport? report, DateTimeOffset now)
  {
    var failure = IsSilent(report, now) ? new(null, "The reader has not reported for too long.") : report?.FindFailure(assignment) ?? report?.General;
    return Decide(assignment, FindKnown(assignment, report, now), failure, now);
  }

  /// <returns>When the grace period of the account ends or has ended, or <see langword="null"/> when none runs, or it is unlimited.</returns>
  public DateTimeOffset? FindGraceEnd(Assignment assignment, RulesReport? report, DateTimeOffset now) => FindKnown(assignment, report, now)?.GraceEnds(_periods);

  private KnownRules? FindKnown(Assignment assignment, RulesReport? report, DateTimeOffset now) =>
    report?.FindKnown(assignment) is { } known ? _watch.Judge(known, report.At, now) : null;

  /// <summary>Decides without a report, from rules that were just read.</summary>
  public Decision Decide(Assignment assignment, KnownRules? known, ReadFailure? failure, DateTimeOffset now)
  {
    var locks = canLock && assignment.Lock;
    var kind = failure is null ? "" : failure.Problem?.ToString() ?? failure.Message;
    return known is null
      ? new($"nothing is restricted, as the rules were never read.{(failure is null ? "" : $" {failure.Advice}")}", kind, new(IsAllowed: true, null, null, null, null))
      : Decide(known with { Rules = assignment.Enforce.Limit(known.Rules) }, failure, now, locks, kind);
  }

  private Decision Decide(KnownRules known, ReadFailure? failure, DateTimeOffset now, bool locks, string kind) =>
    new(Describe(known, failure, now, now, locks, failure?.Advice), Describe(known, failure, now, LongAgo, locks, kind), _text.ToState(known, now));

  private string Describe(KnownRules known, ReadFailure? failure, DateTimeOffset now, DateTimeOffset seenFrom, bool locks, string? problem)
  {
    var text = _text.Describe(known, now, seenFrom, locks);
    // The family can fail alone, which does not matter for the rules.
    if (failure is null || known.FailingSince is null)
    {
      return $"{text}.";
    }
    var end = known.GraceEnds(_periods);
    var grace = end is null ? "They apply without a time limit"
      : end > now ? $"They apply until {_text.Clock(end.Value, seenFrom)}, then it {(locks ? "locks" : "would lock")}"
      : "Their grace period is over";
    return $"{text}. {problem} The last known rules are from {_text.Clock(known.ReadAt, seenFrom)}. {grace}.";
  }
}
