using FamilyLink.Core;
using FamilyLinkWindows.Messages;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

public sealed class DecisionTextTests
{
  private static string Describe(ScreenTimeRules rules, DateTimeOffset now) => new DecisionText(new(Zagreb), new(null, null), Zagreb).Describe(new(rules, now), now, now);

  [Fact]
  public void WhatApplies_IsSaidInWords()
  {
    var bedtime = Weekly with { SchoolTimeOn = false };

    Assert.Equal("allowed until 21:30, then bedtime until 07:00", Describe(bedtime, At(18)));
    Assert.Equal("would lock: bedtime until 07:00", Describe(bedtime, At(22)));
    Assert.Equal("would lock: school time until 13:00", Describe(Weekly, At(9)));
    Assert.Equal("allowed, and nothing is planned", Describe(new(), At(18)));
    Assert.Equal("would lock: locked by a parent, until a parent unlocks it", Describe(new() { Action = new ParentAction.Lock(At(12)) }, At(18)));
  }

  /// <summary>The end of bonus time only matters when a restriction is running by then.</summary>
  [Fact]
  public void BonusTime_LooksAheadToTheNextRestriction()
  {
    ScreenTimeRules Bonus(int from, int minutes) => Weekly with { Action = new ParentAction.Bonus(At(from), TimeSpan.FromMinutes(minutes)) };

    Assert.Equal("allowed, with bonus time until 22:30, then bedtime until 07:00", Describe(Bonus(21, 90), At(22)));
    Assert.Equal("allowed, with bonus time until 21:30, then bedtime until 07:00", Describe(Bonus(18, 30), At(18, 10)));
  }

  [Fact]
  public void AnotherDay_IsNamed()
  {
    var onlySunday = new ScreenTimeRules { BedtimeOn = true, Windows = [new(ScheduleKind.Bedtime, DayOfWeek.Sunday, new(21, 0), new(7, 0))] };

    Assert.Equal("allowed until Sunday 21:00, then bedtime until 07:00", Describe(onlySunday, At(18)));
  }

  /// <summary>It stays locked after that, so naming the end of bedtime would promise something wrong.</summary>
  [Fact]
  public void AGracePeriodThatEndsDuringBedtime_LeavesOutTheEndOfBedtime()
  {
    var known = new KnownRules(Weekly, At(21)).Failed(At(21, 5), needsParent: false);

    var text = new DecisionText(new(Zagreb), new(TimeSpan.FromHours(2), null), Zagreb).Describe(known, At(22), At(22));

    Assert.Equal("would lock: bedtime", text);
  }

  [Theory]
  [InlineData(25, 23, "23:00")]
  [InlineData(26, 7, "07:00")]
  [InlineData(26, 21, "Saturday 21:00")]
  [InlineData(24, 23, "Thursday 23:00")]
  [InlineData(31, 7, "Thursday 07:00")]
  [InlineData(15, 7, "15 December 2026 07:00")]
  public void ATime_NamesTheDay_UnlessItIsClear(int day, int hour, string expected) =>
    Assert.Equal(expected, new DecisionText(new(Zagreb), new(null, null), Zagreb).Clock(At(hour, day: day), At(18)));

  /// <summary>A grace period that begins at 01:29 ends one day later, and "until 01:29" would look like something that is over.</summary>
  [Fact]
  public void AlmostADayAhead_TheDayIsNamed() =>
    Assert.Equal("Saturday 01:29", new DecisionText(new(Zagreb), new(null, null), Zagreb).Clock(At(1, 29, day: 26), At(1, 30)));

  /// <summary>It must not look as if it were applied, as nobody counts the time then.</summary>
  [Fact]
  public void ByHand_TheDailyLimitIsShown_ButDoesNotDecide()
  {
    var rules = new ScreenTimeRules { DailyLimitChanges = new Dictionary<DateOnly, int?> { [new(2026, 12, 25)] = 0 } };

    Assert.Equal("allowed, and nothing is planned. Daily limit of 0 minutes, which only the installed program applies", Describe(rules, At(18)));
  }

  /// <summary>As the installed program does it, with a grace period of a day.</summary>
  private static Decision Decide(KnownRules known, ExtraTime? extra, DateTimeOffset now, TimeSpan? used = null, bool enabled = true, bool canLock = true) =>
    new Decisions(new() { TimeZone = Zagreb.Id }, Zagreb, now, canLock).Decide(AnasPhone with { Enabled = enabled, ExtraTime = extra }, known, known.FailingSince is null ? null : new(null, "It does not work."), now, new(used ?? TimeSpan.Zero));

  private static ScreenTimeRules Limit(int minutes, ScreenTimeRules? rules = null) =>
    (rules ?? new()) with { LimitResetsAt = new(6, 0), DailyLimits = Enum.GetValues<DayOfWeek>().ToDictionary(d => d, _ => minutes) };

  [Fact]
  public void ExtraTime_IsNamed_WithWhatFollows()
  {
    var known = new KnownRules(Weekly with { SchoolTimeOn = false }, At(18));

    var beyond = Decide(known, new(At(18), At(23)), At(22));
    Assert.Equal("allowed, with extra time until 23:00, then bedtime until 07:00.", beyond.Text);
    Assert.Equal((At(23), At(23)), (beyond.State.LocksAt, beyond.State.ExtraEnds));
    // It can also end before anything would lock, such as when a parent has changed the rules since.
    var before = Decide(known, new(At(18), At(20)), At(19));
    Assert.Equal("allowed until 21:30, then bedtime until 07:00. Extra time until 20:00.", before.Text);
    Assert.Equal((At(21, 30), At(20)), (before.State.LocksAt, before.State.ExtraEnds));
    Assert.Equal("allowed, and nothing is planned. Extra time until 20:00.", Decide(new(new(), At(18)), new(At(18), At(20)), At(19)).Text);
    Assert.Equal("allowed, with extra time until 20:00, then locked by a parent, until a parent unlocks it.",
      Decide(new(new() { Action = new ParentAction.Lock(At(17)) }, At(18)), new(At(18), At(20)), At(19)).Text);
    Assert.Equal("allowed until 21:30, then bedtime until 07:00.", Decide(known, new(At(18), At(20)), At(20)).Text);
  }

  /// <summary>The time is used up at 19:10. With a break, that comes later, but not the end of the extra time.</summary>
  [Fact]
  public void ExtraTime_WithADailyLimit_LooksAheadAsIfThePCWereInUse()
  {
    var known = new KnownRules(Limit(60), At(18));

    var used = Decide(known, new(At(18), At(20)), At(19), TimeSpan.FromMinutes(50));
    Assert.Equal("allowed, with extra time until 20:00, then the time for today is used up, until 06:00. 50 of 60 minutes are used today.", used.Text);
    Assert.Equal((At(20), LockReason.DailyLimit, 10), (used.State.LocksAt, used.State.Reason, used.State.MinutesLeft));
    var over = Decide(known, new(At(18), At(20)), At(19), TimeSpan.FromMinutes(70));
    Assert.Equal((true, At(20), 0), (over.IsAllowed, over.State.LocksAt, over.State.MinutesLeft));

    var early = Decide(known, new(At(18), At(19, 30)), At(19));
    Assert.Equal("allowed until the time for today is used up. Extra time until 19:30. 0 of 60 minutes are used today.", early.Text);
    Assert.Equal(At(20), early.State.LocksAt);
  }

  /// <summary>Only the time after 06:00 belongs to the new day.</summary>
  [Theory]
  [InlineData(8, 60, 8, 0)]
  [InlineData(8, 180, 9, 0)]
  [InlineData(5, 60, 5, 0)]
  public void ExtraTimeOverNight_CountsForTheRightDay(int end, int limit, int hour, int minute) =>
    Assert.Equal(At(hour, minute, day: 26), Decide(new(Limit(limit), At(18)), new(At(18), At(end, day: 26)), At(23), TimeSpan.FromMinutes(limit)).State.LocksAt);

  /// <summary>Bonus time does not count, also not when extra time runs next to it.</summary>
  [Fact]
  public void ExtraTimeNextToBonusTime_CountsAfterTheBonus()
  {
    var known = new KnownRules(Limit(60) with { Action = new ParentAction.Bonus(At(18), TimeSpan.FromHours(1)) }, At(18));

    var during = Decide(known, new(At(18), At(19, 30)), At(18, 30));
    Assert.False(during.IsCounted);
    Assert.Equal(At(20), during.State.LocksAt);
    Assert.Null(during.State.BonusEnds);
    Assert.True(Decide(known, new(At(18), At(19, 30)), At(19)).IsCounted);
  }

  /// <summary>The clock goes back at 03:00 on 25 October 2026, so 02:30 comes twice. An amount of time stays that amount.</summary>
  [Fact]
  public void ExtraTime_LastsAsLongAsPromised_WhenTheClocksChange()
  {
    var given = new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.FromHours(2));
    var known = new KnownRules(Weekly, given);

    Assert.Equal("allowed, with extra time until 02:30, then bedtime until 07:00.", Decide(known, new(given, given.AddHours(2)), given).Text);
    Assert.True(Decide(known, new(given, given.AddHours(2)), given.AddMinutes(119)).IsAllowed);
    Assert.False(Decide(known, new(given, given.AddHours(2)), given.AddHours(2)).IsAllowed);
  }

  /// <summary>The child is told when it really locks, and the log does not promise a lock that does not come.</summary>
  [Theory]
  [InlineData(19, 20, "They apply until 19:00.", 20)]
  [InlineData(21, 20, "They apply until 21:00, then it locks.", 21)]
  public void ExtraTime_CanBeLongerThanAGracePeriod(int graceEnds, int extraEnds, string expected, int locksAt)
  {
    var known = new KnownRules(new(), At(17, day: 24)).Failed(At(graceEnds, day: 24), needsParent: true);

    var decision = Decide(known, new(At(18), At(extraEnds)), At(18, 30));

    Assert.EndsWith(expected, decision.Text, StringComparison.Ordinal);
    Assert.Equal((At(locksAt), LockReason.RulesTooOld, At(locksAt)), (decision.State.LocksAt, decision.State.Reason, decision.State.GraceEnds));
    if (graceEnds < extraEnds)
    {
      Assert.Contains("Their grace period is over", Decide(known, new(At(18), At(extraEnds)), At(19, 30)).Text, StringComparison.Ordinal);
    }
  }

  /// <summary>Nothing locks then, so there is nothing to put off.</summary>
  [Fact]
  public void ByHand_ThereIsNoExtraTime() =>
    Assert.Equal("would lock: bedtime until 07:00.", Decide(new(Weekly, At(22)), new(At(18), At(23)), At(22), canLock: false).Text);

  /// <summary>Nobody counts the time then, so the limit must not look as if it could be reached.</summary>
  [Fact]
  public void WhileTheRulesAreDisabled_TheDailyLimitIsOnlyNamed()
  {
    Assert.Equal("allowed, and nothing is planned. Daily limit of 60 minutes, which only counts while the rules are enabled.",
      Decide(new(Limit(60), At(18)), null, At(18), TimeSpan.FromMinutes(70), enabled: false).Text);
    Assert.Equal("would lock: bedtime until 07:00.", Decide(new(Weekly, At(22)), null, At(22), enabled: false).Text);
  }
}
