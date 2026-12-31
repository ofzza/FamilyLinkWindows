using System.Globalization;

namespace FamilyLinkWindows.Messages;

/// <summary>Everything that the child can read. All in one place, so that another language can be added.</summary>
public static class Texts
{
  private static readonly CultureInfo Language = CultureInfo.InvariantCulture;

  /// <summary>The name of the app, in its window and in the notifications.</summary>
  public const string AppName = "Screen time";

  public const string First =
    "From now on, you are warned here before this PC locks. If Windows asks about urgent notifications, allow them. Otherwise, you do not see the warnings during a game.";

  /// <summary>In a few words, for the tray icon and the top of the window.</summary>
  public static string Headline(ChildState state, DateTimeOffset now) => state switch
  {
    { IsAllowed: false } => "Locked",
    { LocksAt: { } at } => $"You can use this PC until {Clock(at, now)}",
    _ => "You can use this PC",
  };

  /// <summary>The rest of the window, or <see langword="null"/> when there is nothing more to say.</summary>
  public static string? Details(ChildState state) => state switch
  {
    { Reason: { } reason, IsAllowed: false } => Capital(Because(reason)) + ".",
    { Reason: { } reason, LocksAt: not null } => $"Then it locks: {Because(reason)}.",
    _ => null,
  };

  /// <summary>
  /// Until when a parent has given extra time, or how much bonus time is left, and how much of the daily limit, or
  /// <see langword="null"/> without any of them. It can be more than until the next lock.
  /// </summary>
  public static string? Left(ChildState state, DateTimeOffset now) => Left(state, now, "A parent has given you extra time");

  private static string? Left(ChildState state, DateTimeOffset now, string extraTime)
  {
    var today = state.MinutesLeft is { } minutes ? $"{Duration(minutes)} left today" : null;
    if (state.ExtraEnds is { } extra && extra > now)
    {
      return $"{extraTime} until {Clock(extra, now)}" + (state.MinutesLeft > 0 ? $". {today}" : "");
    }
    if (state.BonusEnds - now is not { } bonus || bonus <= TimeSpan.Zero)
    {
      return today;
    }
    return $"{Duration((int)Math.Ceiling(bonus.TotalMinutes))} of bonus time left" + (state.MinutesLeft > 0 ? $", then {today}" : "");
  }

  private static string Duration(int minutes)
  {
    static string Amount(int number, string unit) => $"{number} {unit}{(number == 1 ? "" : "s")}";
    var (hours, rest) = Math.DivRem(minutes, 60);
    return hours == 0 ? Amount(rest, "minute") : rest == 0 ? Amount(hours, "hour") : $"{Amount(hours, "hour")} {Amount(rest, "minute")}";
  }

  /// <summary>For the tray icon, which only has room for the most important.</summary>
  public static string Short(ChildState state, DateTimeOffset now) => string.Join('\n',
    new[] { Headline(state, now), state.FailingSince is null ? null : "The screen time rules cannot be read", Left(state, now, "Extra time") }.OfType<string>());

  /// <summary>That a parent is needed, or <see langword="null"/> when nothing is wrong.</summary>
  public static string? Problem(ChildState state, DateTimeOffset now) => state.FailingSince is null ? null
    : "The screen time rules cannot be read. Please get a parent."
      + (state is { IsAllowed: true, GraceEnds: { } end } ? $" Without that, this PC locks {At(end, now)}." : "");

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
  private static string Clock(DateTimeOffset at, DateTimeOffset now) =>
    at.ToString(IsSoon(at, now) ? "HH:mm" : Days(at, now) < 7 ? "dddd HH:mm" : "d MMMM HH:mm", Language);

  private static bool IsSoon(DateTimeOffset at, DateTimeOffset now) =>
    Days(at, now) is var days && (days <= 0 || days == 1 && at.Hour < 12 && at - now < TimeSpan.FromHours(18));

  private static int Days(DateTimeOffset at, DateTimeOffset now) => (at.Date - now.ToOffset(at.Offset).Date).Days;

  private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
