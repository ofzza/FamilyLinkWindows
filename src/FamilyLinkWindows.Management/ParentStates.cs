using FamilyLink.Reader;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>Puts together what the parent's app shows. Used by the decider for its icon, and by its window for changes.</summary>
internal static class ParentStates
{
  public static ReadingProblem Silent { get; } = new("The reader has not reported for too long. It may have stopped.", NeedsParent: true, NeedsSignIn: false);

  /// <param name="settings">Who is set up.</param>
  /// <param name="report">What the reader has left.</param>
  /// <param name="isSilent">Whether the reader has not reported for too long.</param>
  /// <param name="timeZone">The time zone of the rules.</param>
  /// <param name="decide">What applies to an account.</param>
  public static ParentState Create(Settings settings, RulesReport? report, bool isSilent, TimeZoneInfo timeZone, Func<Assignment, ChildState> decide) => new(
    [.. settings.Assignments.Select(a => new ParentAccount(a.Account.Id, a.Account.Name, a.Child.Name, a.FollowedDevice.Name, a.Enabled, report?.FindKnown(a) is not null, decide(a)))],
    // Only a file from before the first read has none.
    report is null || report.At == DateTimeOffset.MinValue ? null : TimeZoneInfo.ConvertTime(report.At, timeZone),
    isSilent ? Silent : report is null ? null : FindProblem(settings, report));

  /// <summary>The one that a parent can do most about. There is only room for one.</summary>
  private static ReadingProblem? FindProblem(Settings settings, RulesReport report)
  {
    var problems = settings.Assignments.Select(a => report.FindFailure(a) is not { } failure ? null
      : failure == ReadFailure.DeviceIsGone ? new($"Family Link does not list {a.FollowedDevice.Name} of {a.Child.Name} any more. Choose another device.", NeedsParent: true, NeedsSignIn: false)
      : ToProblem(failure)).ToList();
    // The family can fail alone, which does not matter while the rules can be read.
    if (report.General is { } general && !settings.Assignments.Any(a => report.FindKnown(a) is { FailingSince: null }))
    {
      problems.Add(ToProblem(general));
    }
    return problems.OfType<ReadingProblem>().OrderByDescending(p => p.NeedsSignIn).ThenByDescending(p => p.NeedsParent).FirstOrDefault();
  }

  private static ReadingProblem ToProblem(ReadFailure failure) => new(failure.Message, failure.NeedsParent, failure.Problem == ReadProblem.SignedOut);
}
