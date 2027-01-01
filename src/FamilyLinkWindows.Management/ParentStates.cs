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
    [.. settings.Assignments.Select(a => new ParentAccount(a.Account.Id, a.Account.Name, a.Follows?.Child.Name, a.Follows?.Device.Name, a.Enabled, !a.TakesFromFamilyLink || report?.FindKnown(a) is not null, decide(a)))],
    // Only a file from before the first read has none.
    !settings.UseFamilyLink || report is null || report.At == DateTimeOffset.MinValue ? null : TimeZoneInfo.ConvertTime(report.At, timeZone),
    !settings.UseFamilyLink ? null : isSilent ? Silent : report is null ? null : FindProblem(settings, report))
  {
    UsesFamilyLink = settings.UseFamilyLink,
  };

  /// <summary>The one that a parent can do most about. There is only room for one.</summary>
  private static ReadingProblem? FindProblem(Settings settings, RulesReport report)
  {
    var problems = settings.Assignments.Select(a => report.FindFailure(a) is not { } failure ? null
      : failure == ReadFailure.DeviceIsGone ? new($"Family Link does not list {a.Follows!.Device.Name} of {a.Follows.Child.Name} any more. Choose another device.", a.TakesFromFamilyLink, NeedsSignIn: false)
      : ToProblem(failure, a.TakesFromFamilyLink)).ToList();
    // The family can fail alone, which does not matter while the rules can be read.
    if (report.General is { } general && !settings.Assignments.Any(a => report.FindKnown(a) is { FailingSince: null }))
    {
      problems.Add(ToProblem(general, settings.TakesFromFamilyLink));
    }
    return problems.OfType<ReadingProblem>().OrderByDescending(p => p.NeedsSignIn).ThenByDescending(p => p.NeedsParent).FirstOrDefault();
  }

  /// <summary>When nothing comes from Family Link, it can be seen, but nobody has to do something about it.</summary>
  private static ReadingProblem ToProblem(ReadFailure failure, bool matters) => new(failure.Message, failure.NeedsParent && matters, failure.Problem == ReadProblem.SignedOut);
}
