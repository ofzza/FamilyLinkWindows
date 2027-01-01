using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <summary>
/// What a parent can change about where the rules come from, so that <c>--setup</c> and the parent's app do and ask the same.
/// Nothing here reads or saves anything.
/// </summary>
internal static class RuleChanges
{
  public static string Name(RuleKind rule) => rule switch { RuleKind.Bedtime => "Bedtime", RuleKind.SchoolTime => "School time", _ => "Daily limit" };

  /// <summary>Only asked for an account that takes nothing from Family Link yet. Another device later keeps the sources.</summary>
  public static string UseEverythingQuestion(string account) =>
    $"Use everything from Family Link for {account}? That is bedtime, school time, the daily limit, and your locks, unlocks and bonus time there. Otherwise, nothing changes until you choose it for each of them.";

  public static Assignment Follow(Assignment assignment, Followed device, bool usesEverything)
  {
    var followed = assignment with { Follows = device };
    return !usesEverything ? followed : Enum.GetValues<RuleKind>().Aggregate(followed with { FamilyLinkActions = true }, (a, rule) => a.WithSource(rule, Source.FamilyLink));
  }

  /// <summary>What Family Link says about a rule, in the same words as what is set on the PC.</summary>
  public static string InFamilyLink(ScreenTimeRules rules, RuleKind rule) => rule switch
  {
    RuleKind.Bedtime => WeekText.Write(RuleSources.HoursOf(rules, ScheduleKind.Bedtime)),
    RuleKind.SchoolTime => WeekText.Write(RuleSources.HoursOf(rules, ScheduleKind.SchoolTime)),
    _ => WeekText.Write(RuleSources.LimitsOf(rules)),
  };

  public static bool IsOnInFamilyLink(ScreenTimeRules rules, RuleKind rule) => rule switch
  {
    RuleKind.Bedtime => rules.BedtimeOn,
    RuleKind.SchoolTime => rules.SchoolTimeOn,
    _ => rules.DailyLimits.Count > 0,
  };

  /// <summary>Whether a parent has to say which hours to keep, as Family Link and the PC have different ones.</summary>
  /// <param name="assignment">The account.</param>
  /// <param name="rule">The rule that moves to the PC.</param>
  /// <param name="last">The last known rules of the device, or <see langword="null"/> when they were never read.</param>
  public static bool HasOtherHours(Assignment assignment, RuleKind rule, ScreenTimeRules? last) =>
    assignment.SourceOf(rule) == Source.FamilyLink && last is not null
    && InFamilyLink(last, rule) is var theirs && theirs != WeekText.None
    && assignment.OnPc(rule) is var ours && ours != WeekText.None && ours != theirs;

  /// <summary>Lets one rule apply as it is set on the PC. It starts with what Family Link said last.</summary>
  /// <param name="assignment">The account.</param>
  /// <param name="rule">The rule.</param>
  /// <param name="last"><inheritdoc cref="HasOtherHours" path="/param[@name='last']"/></param>
  /// <param name="keepsPc">Whether to keep what was entered on the PC before.</param>
  public static Assignment MoveToPc(Assignment assignment, RuleKind rule, ScreenTimeRules? last, bool keepsPc)
  {
    var moved = assignment.WithSource(rule, Source.Pc);
    return keepsPc || assignment.SourceOf(rule) != Source.FamilyLink || last is null || InFamilyLink(last, rule) is WeekText.None ? moved : moved.WithOnPc(rule, InFamilyLink(last, rule));
  }

  /// <summary>
  /// Ends following a device, and keeps everything as it is now: each rule with its last hours, one that is off in Family
  /// Link stays off, and a lock stays too.
  /// </summary>
  public static Assignment StopFollowing(Assignment assignment, ScreenTimeRules? last, Func<RuleKind, bool> keepsPc)
  {
    var moved = Enum.GetValues<RuleKind>().Where(r => assignment.SourceOf(r) == Source.FamilyLink).Aggregate(assignment, (a, rule) =>
      last is not null && !IsOnInFamilyLink(last, rule)
        ? MoveToPc(a, rule, last, keepsPc(rule)).WithSource(rule, Source.Off)
        : MoveToPc(a, rule, last, keepsPc(rule)));
    return moved with
    {
      Follows = null,
      FamilyLinkActions = false,
      ParentAction = RuleSources.Newest(assignment.ParentAction, assignment.FamilyLinkActions ? last?.Action : null),
    };
  }

  /// <summary>The same for every account. The reader then rests.</summary>
  public static Settings StopUsingFamilyLink(Settings settings, Func<Assignment, ScreenTimeRules?> last, Func<Assignment, RuleKind, bool> keepsPc) => settings with
  {
    UseFamilyLink = false,
    Assignments = [.. settings.Assignments.Select(a => StopFollowing(a, last(a), rule => keepsPc(a, rule)))],
  };
}
