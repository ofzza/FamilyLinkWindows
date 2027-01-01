using System.Text.Json.Serialization;

namespace FamilyLink.Core;

public enum ScheduleKind { Bedtime, SchoolTime }

/// <summary>A weekly schedule entry. It belongs to the day it starts on and may run past midnight.</summary>
public sealed record WeeklyWindow(ScheduleKind Kind, DayOfWeek Day, TimeOnly Start, TimeOnly End, bool Enabled = true);

/// <summary>A change to a schedule for one date only. Without hours, the weekly ones apply.</summary>
public sealed record ScheduleChange(ScheduleKind Kind, DateOnly Date, bool On, TimeOnly? Start = null, TimeOnly? End = null);

/// <summary>What a parent last did to the device by hand. Google keeps one such action per device.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(Lock), "lock")]
[JsonDerivedType(typeof(Unlock), "unlock")]
[JsonDerivedType(typeof(Bonus), "bonus")]
public abstract record ParentAction
{
  private ParentAction() { }

  /// <summary>When it was done. Only the newest action counts.</summary>
  public abstract DateTimeOffset At { get; init; }

  public sealed record Lock(DateTimeOffset At) : ParentAction;

  /// <summary>Lifts the restrictions that were already in force at that moment, not later ones.</summary>
  public sealed record Unlock(DateTimeOffset At) : ParentAction;

  /// <summary>Extra time that starts when it is granted and overrules schedules and the daily limit.</summary>
  public sealed record Bonus(DateTimeOffset At, TimeSpan Duration) : ParentAction;
}

/// <summary>
/// Everything needed to decide on access without a connection. Changes for one day carry their date,
/// so a stored copy stays correct when it is used on later days.
/// </summary>
public sealed record ScreenTimeRules
{
  public bool BedtimeOn { get; init; }

  public bool SchoolTimeOn { get; init; }

  public IReadOnlyList<WeeklyWindow> Windows { get; init; } = [];

  public IReadOnlyList<ScheduleChange> ScheduleChanges { get; init; } = [];

  /// <summary>Minutes per weekday; a day that is missing has no limit.</summary>
  public IReadOnlyDictionary<DayOfWeek, int> DailyLimits { get; init; } = new Dictionary<DayOfWeek, int>();

  /// <summary>Limits that replace the weekly one on a single date. <see langword="null"/> is no limit on that date.</summary>
  public IReadOnlyDictionary<DateOnly, int?> DailyLimitChanges { get; init; } = new Dictionary<DateOnly, int?>();

  /// <summary>When used time starts again from zero, and so when one limit day ends and the next begins.</summary>
  public TimeOnly LimitResetsAt { get; init; } = TimeOnly.MinValue;

  public ParentAction? Action { get; init; }

  /// <summary>When the bonus time ends that is running now, or <see langword="null"/> without any. Time on the device does not count until then.</summary>
  public DateTimeOffset? BonusEnds(DateTimeOffset now) =>
    Action is ParentAction.Bonus bonus && bonus.At <= now && now < bonus.At + bonus.Duration ? bonus.At + bonus.Duration : null;
}
