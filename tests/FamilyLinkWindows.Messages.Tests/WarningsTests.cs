namespace FamilyLinkWindows.Messages.Tests;

public sealed class WarningsTests
{
  // Friday 25 December 2026
  private static DateTimeOffset At(int hour, int minute = 0, int second = 0, int day = 25) => new(2026, 12, day, hour, minute, second, TimeSpan.FromHours(1));

  private static ChildState Until(DateTimeOffset at, LockReason reason = LockReason.Bedtime) => new(true, at, reason, null, null);

  private static readonly ChildState Free = new(true, null, null, null, null);

  /// <summary>Asks every second, as the app does. Returns what is shown, with the time.</summary>
  private static List<string> Run(DateTimeOffset start, DateTimeOffset end, Func<DateTimeOffset, ChildState> state, Warnings? warnings = null)
  {
    warnings ??= new();
    List<string> shown = [];
    for (var now = start; now <= end; now = now.AddSeconds(1))
    {
      if (warnings.Next(state(now), now) is { } text)
      {
        shown.Add($"{now:HH:mm:ss} {text}");
      }
    }
    return shown;
  }

  [Fact]
  public void TheChildIsWarned_15_5_And1MinutesBefore() => Assert.Equal(
    [
      "21:15:00 This PC locks in 15 minutes, at 21:30: it is bedtime.",
      "21:25:00 This PC locks in 5 minutes, at 21:30: it is bedtime.",
      "21:29:00 This PC locks in 1 minute, at 21:30: it is bedtime.",
    ], Run(At(20), At(21, 40), now => now < At(21, 30) ? Until(At(21, 30)) : new(false, null, LockReason.Bedtime, null, null)));

  [Fact]
  public void WhoeverSignsInLate_IsToldAtOnce() => Assert.Equal(
    [
      "21:22:30 This PC locks in 8 minutes, at 21:30: it is bedtime.",
      "21:25:00 This PC locks in 5 minutes, at 21:30: it is bedtime.",
      "21:29:00 This PC locks in 1 minute, at 21:30: it is bedtime.",
    ], Run(At(21, 22, 30), At(21, 29, 59), _ => Until(At(21, 30))));

  [Fact]
  public void InTheLastSeconds_ThereIsOnlyOneWarning() =>
    Assert.Equal(["21:29:40 This PC locks in 1 minute, at 21:30: it is bedtime."], Run(At(21, 29, 40), At(21, 29, 59), _ => Until(At(21, 30))));

  /// <summary>A parent gives more time after the second warning.</summary>
  [Fact]
  public void WhenTheEndMoves_TheWarningsStartOver() => Assert.Equal(
    ["21:15:00", "21:25:00", "21:45:00", "21:55:00", "21:59:00"],
    Run(At(21), At(21, 59, 59), now => Until(now < At(21, 26) ? At(21, 30) : At(22))).Select(t => t[..8]));

  /// <summary>It is given after a lock, and ends with another one.</summary>
  [Fact]
  public void BeforeExtraTimeEnds_TheChildIsWarnedAgain() => Assert.Equal(
    ["21:15:00", "21:25:00", "21:29:00", "21:50:00", "22:00:00", "22:04:00"],
    Run(At(21), At(22, 10), now => now < At(21, 30) ? Until(At(21, 30))
      : now < At(21, 35) || now >= At(22, 5) ? new(false, null, LockReason.Bedtime, null, null)
      : Until(At(22, 5)) with { ExtraEnds = At(22, 5) }).Select(t => t[..8]));

  [Fact]
  public void WhenTheEndComesCloser_TheChildIsToldTheNewTime() => Assert.Equal(
    ["21:15:00 This PC locks in 15 minutes, at 21:30: it is bedtime.", "21:16:00 This PC locks in 4 minutes, at 21:20: it is bedtime.", "21:19:00 This PC locks in 1 minute, at 21:20: it is bedtime."],
    Run(At(21), At(21, 19, 59), now => Until(now < At(21, 16) ? At(21, 30) : At(21, 20))));

  /// <summary>The same bedtime comes back after a lock that nobody could foresee.</summary>
  [Fact]
  public void AfterALock_TheChildIsWarnedAgain()
  {
    var shown = Run(At(21, 14), At(21, 29, 59), now => now >= At(21, 16) && now < At(21, 18) ? new(false, null, LockReason.Parent, null, null) : Until(At(21, 30)));

    Assert.Equal(["21:15:00", "21:18:00", "21:25:00", "21:29:00"], shown.Select(t => t[..8]));
  }

  /// <summary>
  /// The time for today runs out while the PC is used, so the end moves with every break. The decider tells it every few
  /// seconds.
  /// </summary>
  [Fact]
  public void ABreak_DoesNotRepeatAWarning()
  {
    // Nobody uses the PC from 18:02 to 18:12, and for half a minute at 18:25.
    static DateTimeOffset End(DateTimeOffset now)
    {
      var told = new DateTimeOffset(now.Ticks - now.Ticks % (5 * TimeSpan.TicksPerSecond), now.Offset);
      TimeSpan Break(DateTimeOffset from, TimeSpan longest) => told <= from ? TimeSpan.Zero : told - from < longest ? told - from : longest;
      return At(18, 16) + Break(At(18, 2), TimeSpan.FromMinutes(10)) + Break(At(18, 25), TimeSpan.FromSeconds(30));
    }

    var shown = Run(At(18), At(18, 26, 29), now => Until(End(now), LockReason.DailyLimit));

    Assert.Equal(["18:01:00", "18:21:00", "18:25:00"], shown.Select(t => t[..8]));
    Assert.Equal("18:01:00 This PC locks in 15 minutes, at 18:16: the time for today is used up.", shown[0]);
  }

  /// <summary>A parent raises the limit, and later lowers it.</summary>
  [Fact]
  public void MoreTimeOrLess_StartsTheWarningsOver()
  {
    var shown = Run(At(18), At(18, 40), now => Until(now < At(18, 6) ? At(18, 10) : now < At(18, 30) ? At(18, 50) : At(18, 41), LockReason.DailyLimit));

    Assert.Equal(["18:00:00", "18:05:00", "18:30:00", "18:36:00", "18:40:00"], shown.Select(t => t[..8]));
  }

  /// <summary>In any order, as a parent writes them.</summary>
  [Fact]
  public void AParent_CanChooseOtherTimes()
  {
    var times = new WarningTimes([2, 30], 10, 20);

    Assert.Equal(["21:00:00", "21:28:00"], Run(At(20), At(21, 29, 59), _ => Until(At(21, 30)) with { Times = times }).Select(t => t[..8]));
    Assert.Equal(["12:10:00", "12:30:00", "12:50:00"], Run(At(12), At(13), _ => Failing(At(12), At(20)) with { Times = times }).Select(t => t[..8]));
    Assert.Empty(Run(At(20), At(21, 29, 59), _ => Until(At(21, 30)) with { Times = times with { BeforeLock = [] } }));
  }

  [Fact]
  public void WithoutAnEnd_NothingIsShown() => Assert.Empty(Run(At(20), At(22), _ => Free));

  private static ChildState Failing(DateTimeOffset since, DateTimeOffset? end) => new(true, end, end is null ? null : LockReason.RulesTooOld, since, end);

  [Fact]
  public void AShortOutage_IsNotWorthANotification() =>
    Assert.Empty(Run(At(12), At(14), now => now >= At(12, 30) && now < At(12, 59) ? Failing(At(12, 30), At(12, 30, day: 26)) : Free));

  [Fact]
  public void AfterHalfAnHour_AndThenEveryHour_TheChildIsAskedToGetAParent()
  {
    var shown = Run(At(12), At(14, 45), _ => Failing(At(12), At(12, day: 26)));

    Assert.Equal(["12:30:00", "13:30:00", "14:30:00"], shown.Select(t => t[..8]));
    Assert.Equal("12:30:00 The screen time rules cannot be read. Please get a parent. Without that, this PC locks on Saturday 12:00.", shown[0]);
  }

  /// <summary>Otherwise there would be two notifications about the same.</summary>
  [Fact]
  public void ShortlyBeforeTheLock_OnlyTheWarningsCome()
  {
    var shown = Run(At(17, 40), At(17, 59, 59), _ => Failing(At(12), At(18)));

    Assert.Equal(["17:40:00", "17:45:00", "17:55:00", "17:59:00"], shown.Select(t => t[..8]));
    Assert.EndsWith("the screen time rules could not be read for too long. Please get a parent.", shown[1], StringComparison.Ordinal);
  }

  [Fact]
  public void WithAnUnlimitedGracePeriod_NobodyIsAsked() => Assert.Empty(Run(At(12), At(16), _ => Failing(At(8), null)));

  [Fact]
  public void AfterARecovery_TheNextOutageStartsOver()
  {
    var warnings = new Warnings();
    Assert.Single(Run(At(12, 30), At(12, 40), _ => Failing(At(12), At(12, day: 26)), warnings));
    Assert.Empty(Run(At(12, 41), At(12, 42), _ => Free, warnings));
    Assert.Single(Run(At(13, 15), At(13, 16), _ => Failing(At(12, 45), At(12, 45, day: 26)), warnings));
  }
}
