using FamilyLink.Core;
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
    Assert.Equal("would lock: locked by a parent, until a parent unlocks it", Describe(new() { Action = new ParentAction.Lock() }, At(18)));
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
}
