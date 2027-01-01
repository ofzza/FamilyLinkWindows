using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <summary>
/// Puts the rules of an account together from where each of them comes from. Everything that decides or shows something
/// works with the result, and does not know about sources.
/// </summary>
internal static class RuleSources
{
  /// <param name="assignment">The account, with the source of each rule.</param>
  /// <param name="read">The last known rules of the device that it follows, or <see langword="null"/> when they were never read.</param>
  /// <param name="dayBegins">When a day begins for a limit that is set on the PC.</param>
  /// <param name="now">The time.</param>
  /// <returns>What applies. It only gets too old when something in it comes from Family Link.</returns>
  public static KnownRules Combine(Assignment assignment, KnownRules? read, TimeOnly dayBegins, DateTimeOffset now)
  {
    var theirs = read?.Rules ?? new();
    bool IsTheirs(ScheduleKind kind) => assignment.SourceOf(ToRule(kind)) == Source.FamilyLink;
    bool IsOn(ScheduleKind kind, bool isOnThere) => assignment.SourceOf(ToRule(kind)) switch { Source.Pc => true, Source.FamilyLink => isOnThere, _ => false };
    var (isLimitOurs, isLimitTheirs) = (assignment.DailyLimit.Source == Source.Pc, assignment.DailyLimit.Source == Source.FamilyLink);
    var rules = new ScreenTimeRules
    {
      BedtimeOn = IsOn(ScheduleKind.Bedtime, theirs.BedtimeOn),
      SchoolTimeOn = IsOn(ScheduleKind.SchoolTime, theirs.SchoolTimeOn),
      Windows =
      [
        .. theirs.Windows.Where(w => IsTheirs(w.Kind)),
        .. OnPc(ScheduleKind.Bedtime, assignment.Bedtime),
        .. OnPc(ScheduleKind.SchoolTime, assignment.SchoolTime),
      ],
      // A change for one day can switch a schedule on by itself.
      ScheduleChanges = [.. theirs.ScheduleChanges.Where(c => IsTheirs(c.Kind))],
      DailyLimits = isLimitOurs ? assignment.DailyLimit.OnPc.Days.ToDictionary(d => d.Day, d => (int)d.Value.TotalMinutes) : isLimitTheirs ? theirs.DailyLimits : new Dictionary<DayOfWeek, int>(),
      DailyLimitChanges = isLimitTheirs ? theirs.DailyLimitChanges : new Dictionary<DateOnly, int?>(),
      LimitResetsAt = isLimitTheirs && read is not null ? theirs.LimitResetsAt : dayBegins,
      Action = Newest(assignment.ParentAction, assignment.FamilyLinkActions ? theirs.Action : null),
    };
    return read is not null && assignment.TakesFromFamilyLink ? read with { Rules = rules } : new(rules, now);
  }

  /// <summary>Whatever a parent did last counts, wherever that was.</summary>
  public static ParentAction? Newest(ParentAction? one, ParentAction? other) => one is null || other?.At > one.At ? other : one;

  /// <summary>The hours of a schedule in Family Link, also when it is switched off there.</summary>
  public static Week<Hours> HoursOf(ScreenTimeRules rules, ScheduleKind kind) => Week<Hours>.From(rules.Windows.Where(w => w.Kind == kind && w.Enabled)
    // The same beginning and end would be a whole day, which a parent cannot enter on the PC.
    .Select(w => (w.Day, new Hours(w.Start, w.End == w.Start ? w.End.AddMinutes(-1) : w.End))));

  public static Week<TimeSpan> LimitsOf(ScreenTimeRules rules) =>
    Week<TimeSpan>.From(rules.DailyLimits.Select(l => (l.Key, TimeSpan.FromMinutes(Math.Min(l.Value, 24 * 60)))));

  public static RuleKind ToRule(ScheduleKind kind) => kind == ScheduleKind.Bedtime ? RuleKind.Bedtime : RuleKind.SchoolTime;

  private static IEnumerable<WeeklyWindow> OnPc(ScheduleKind kind, RuleSetting<Hours> rule) =>
    rule.Source == Source.Pc ? rule.OnPc.Days.Select(d => new WeeklyWindow(kind, d.Day, d.Value.From, d.Value.To)) : [];
}
