using System.Globalization;

namespace FamilyLinkWindows.Messages;

/// <summary>Everything that the child can read. All in one place, so that another language can be added. <see cref="ParentTexts"/> uses some of it.</summary>
public static class Texts
{
  private static readonly CultureInfo Language = CultureInfo.InvariantCulture;

  /// <summary>The name of the app, in its window and in the notifications.</summary>
  public const string AppName = "Screen time";

  public const string First =
    "From now on, you are warned here before this PC locks. If Windows asks about urgent notifications, allow them. Otherwise, you do not see the warnings during a game.";

  /// <summary>What opens the <see cref="Breakdown"/>.</summary>
  public const string More = "Details";

  /// <summary>What matters most to the child: how much time is left.</summary>
  public static string Headline(ChildState state, DateTimeOffset now) => state switch
  {
    { IsAllowed: false } => "Locked",
    { LocksAt: { } at } when LocksSoon(state, now) => $"{Duration(MinutesUntil(at, now))} left",
    { LocksAt: { } at } => $"You can use this PC until {Clock(at, now)}",
    _ => "You can use this PC",
  };

  /// <summary>When the PC locks, or why it is locked, or <see langword="null"/> when the headline already says everything.</summary>
  public static string? Below(ChildState state, DateTimeOffset now) => state switch
  {
    { IsAllowed: false, Reason: { } reason } => $"{Capital(Because(reason))}.",
    { LocksAt: { } at } when LocksSoon(state, now) => $"This PC locks {At(at, now)}.",
    _ => null,
  };

  /// <summary>How the time comes about, one line for each part. Nothing that the child needs, so it is only shown when asked for.</summary>
  public static IReadOnlyList<string> Breakdown(ChildState state, DateTimeOffset now)
  {
    if (!state.IsAllowed)
    {
      return [];
    }
    string?[] lines =
    [
      state is { LocksAt: not null, Reason: { } reason } ? $"Why it locks: {Because(reason)}" : null,
      state.MinutesLeft is { } minutes ? $"Daily limit: {(minutes > 0 ? $"{Duration(minutes)} left" : "used up")}" : null,
      Left("Extra time", state.ExtraEnds),
      Left("Bonus time", state.BonusEnds),
      state is { FailingSince: not null, GraceEnds: { } end } && end > now ? $"Last known rules: until {Clock(end, now)}" : null,
    ];
    // As an amount like the daily limit, as several hours next to each other are hard to compare. The app can still have
    // the old state for a moment.
    string? Left(string what, DateTimeOffset? end) => end > now ? $"{what}: {Duration(MinutesUntil(end.Value, now))} left" : null;
    return [.. lines.OfType<string>()];
  }

  /// <summary>Further ahead than a day, an amount of time says less than the day.</summary>
  internal static bool LocksSoon(ChildState state, DateTimeOffset now) => state.IsAllowed && state.LocksAt - now <= TimeSpan.FromDays(1);

  /// <summary>Rounded up, so that there is never nothing left while the PC can still be used.</summary>
  private static int MinutesUntil(DateTimeOffset at, DateTimeOffset now) => Math.Max(1, (int)Math.Ceiling((at - now).TotalMinutes));

  private static string Duration(int minutes)
  {
    static string Amount(int number, string unit) => $"{number} {unit}{(number == 1 ? "" : "s")}";
    var (hours, rest) = Math.DivRem(minutes, 60);
    return hours == 0 ? Amount(rest, "minute") : rest == 0 ? Amount(hours, "hour") : $"{Amount(hours, "hour")} {Amount(rest, "minute")}";
  }

  /// <summary>For the tray icon, which only has room for the most important.</summary>
  public static string Short(ChildState state, DateTimeOffset now) =>
    Headline(state, now)
      + (state.LocksAt is { } at && LocksSoon(state, now) ? $", until {Clock(at, now)}" : "")
      + (state.FailingSince is null ? "" : $"\n{CannotBeRead}");

  private const string CannotBeRead = "The screen time rules cannot be read";

  /// <summary>That a parent is needed, or <see langword="null"/> when nothing is wrong.</summary>
  public static string? Problem(ChildState state) => state.FailingSince is null ? null : $"{CannotBeRead}. Please get a parent.";

  /// <summary>The same as a notification, which also has to say what happens otherwise.</summary>
  public static string? Reminder(ChildState state, DateTimeOffset now) => Problem(state) is not { } problem ? null
    : problem + (state is { IsAllowed: true, GraceEnds: { } end } ? $" Without that, this PC locks {At(end, now)}." : "");

  /// <param name="left">The time that is left, which is rounded up to minutes.</param>
  /// <param name="at">When it locks.</param>
  /// <param name="reason">Why.</param>
  /// <param name="now">The time that days are named from.</param>
  public static string Warning(TimeSpan left, DateTimeOffset at, LockReason reason, DateTimeOffset now)
  {
    var minutes = Math.Max(1, (int)Math.Ceiling(left.TotalMinutes));
    return $"This PC locks in {minutes} {(minutes == 1 ? "minute" : "minutes")}, {At(at, now)}: {Because(reason)}."
      + (reason == LockReason.RulesTooOld ? " Please get a parent." : "");
  }

  private static string Because(LockReason reason) => reason switch
  {
    LockReason.Parent => "a parent has locked it",
    LockReason.Bedtime => "it is bedtime",
    LockReason.SchoolTime => "it is school time",
    LockReason.DailyLimit => "the time for today is used up",
    _ => "the screen time rules could not be read for too long",
  };

  private static string At(DateTimeOffset at, DateTimeOffset now) => (IsSoon(at, now) ? "at " : "on ") + Clock(at, now);

  /// <summary>Leaves out the day for today and the coming morning, when nobody would take it for another day.</summary>
  internal static string Clock(DateTimeOffset at, DateTimeOffset now) =>
    at.ToString(IsSoon(at, now) ? "HH:mm" : Days(at, now) < 7 ? "dddd HH:mm" : "d MMMM HH:mm", Language);

  private static bool IsSoon(DateTimeOffset at, DateTimeOffset now) =>
    Days(at, now) is var days && (days <= 0 || days == 1 && at.Hour < 12 && at - now < TimeSpan.FromHours(18));

  private static int Days(DateTimeOffset at, DateTimeOffset now) => (at.Date - now.ToOffset(at.Offset).Date).Days;

  private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
