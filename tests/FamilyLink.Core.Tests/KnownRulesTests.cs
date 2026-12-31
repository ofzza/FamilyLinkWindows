namespace FamilyLink.Core.Tests;

public sealed class KnownRulesTests
{
  private static readonly ScreenTimePolicy Policy = new(TimeZoneInfo.Utc);
  private static readonly GracePeriods Periods = new(Offline: TimeSpan.FromHours(48), NeedsParent: TimeSpan.FromHours(24));
  private static readonly ScreenTimeRules Bedtime = new()
  {
    BedtimeOn = true,
    Windows = [.. Enum.GetValues<DayOfWeek>().Select(d => new WeeklyWindow(ScheduleKind.Bedtime, d, new(22, 0), new(7, 0)))],
  };

  private static DateTimeOffset At(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, TimeSpan.Zero);

  private static readonly KnownRules Read = new(new(), At(20, 12));

  private static AccessDecision Evaluate(KnownRules known, DateTimeOffset now, GracePeriods? periods = null) =>
    Policy.Evaluate(known, periods ?? Periods, new(TimeSpan.Zero), now);

  [Fact]
  public void WithoutAFailure_NoGracePeriodRuns_HoweverOldTheRulesAre()
  {
    Assert.Null(Read.GraceEnds(Periods));
    Assert.Equal(new(true, AccessReason.NoRestriction, null), Evaluate(Read, At(31, 12)));
  }

  [Fact]
  public void TheFirstFailure_StartsIt_AndLaterOnesDoNotMoveIt()
  {
    var known = Read.Failed(At(20, 13), needsParent: false).Failed(At(21, 13), needsParent: false);

    Assert.Equal(At(22, 13), known.GraceEnds(Periods));
  }

  /// <summary>Unplugging the network must not turn a short grace period into a long one.</summary>
  [Fact]
  public void OnceAParentIsNeeded_GoingOfflineChangesNothing()
  {
    var known = Read.Failed(At(20, 13), needsParent: true).Failed(At(20, 14), needsParent: false);

    Assert.True(known.NeedsParent);
    Assert.Equal(At(21, 13), known.GraceEnds(Periods));
    Assert.Equal(At(21, 13), known.GraceEnds(Periods with { Offline = null }));
  }

  [Fact]
  public void WhenAParentIsNeededLater_TheStartStays()
  {
    var known = Read.Failed(At(20, 13), needsParent: false).Failed(At(21, 6), needsParent: true);

    Assert.Equal(At(21, 13), known.GraceEnds(Periods));
  }

  [Fact]
  public void ItLocksExactlyAtTheEnd_WhateverTheRulesSay()
  {
    var known = (Read with { Rules = new() { Action = new ParentAction.Bonus(At(21, 12), TimeSpan.FromHours(5)) } }).Failed(At(20, 13), needsParent: true);

    Assert.Equal(new(true, AccessReason.BonusTime, At(21, 13)), Evaluate(known, At(21, 13).AddTicks(-1)));
    Assert.Equal(new(false, AccessReason.RulesTooOld, null), Evaluate(known, At(21, 13)));
  }

  [Fact]
  public void TheRulesDecide_WhenTheyChangeBeforeTheEnd()
  {
    var known = (Read with { Rules = Bedtime }).Failed(At(20, 13), needsParent: true);

    Assert.Equal(new(true, AccessReason.NoRestriction, At(20, 22)), Evaluate(known, At(20, 14)));
    Assert.Equal(new(false, AccessReason.Bedtime, At(21, 7)), Evaluate(known, At(20, 23)));
  }

  /// <summary>It stays locked after such a bedtime, so naming its end would promise something wrong.</summary>
  [Fact]
  public void ALockThatRunsIntoTheEnd_HasNoKnownEnd()
  {
    var known = (Read with { Rules = Bedtime }).Failed(At(20, 3), needsParent: true);

    Assert.Equal(new(false, AccessReason.Bedtime, null), Evaluate(known, At(20, 23)));
  }

  [Fact]
  public void AnUnlimitedGracePeriod_NeverEnds()
  {
    var known = Read.Failed(At(1, 0), needsParent: false);

    Assert.Null(known.GraceEnds(Periods with { Offline = null }));
    Assert.True(Evaluate(known, At(31, 0), Periods with { Offline = null }).Allowed);
  }

  [Fact]
  public void WithoutAGracePeriod_ItLocksAtTheFirstFailure() =>
    Assert.Equal(AccessReason.RulesTooOld, Evaluate(Read.Failed(At(20, 13), needsParent: false), At(20, 13), new(TimeSpan.Zero, TimeSpan.Zero)).Reason);

  /// <summary>It never makes one shorter, and does not start or limit one.</summary>
  [Fact]
  public void MoreTime_OnlyDelaysTheEnd()
  {
    var known = Read.Failed(At(20, 13), needsParent: true);
    var end = known.GraceEnds(Periods)!.Value;

    Assert.Equal(end.AddMinutes(15), known.GraceEnds(Periods with { ExtendedUntil = end.AddMinutes(15) }));
    Assert.Equal(end, known.GraceEnds(Periods with { ExtendedUntil = end.AddMinutes(-15) }));
    Assert.Null(known.GraceEnds(Periods with { NeedsParent = null, ExtendedUntil = end }));
    Assert.Null(Read.GraceEnds(Periods with { ExtendedUntil = end }));
  }

  private static readonly ExtraTime Evening = new(At(20, 20), At(20, 23));

  private static KnownRules WithExtra(ParentAction? action = null, ScreenTimeRules? rules = null) =>
    new((rules ?? Bedtime) with { Action = action }, At(20, 12)) { Extra = Evening };

  public static TheoryData<string> Restrictions => ["bedtime", "school time", "daily limit", "an older lock", "a grace period that has ended"];

  [Theory]
  [MemberData(nameof(Restrictions))]
  public void DuringExtraTime_NothingLocks_AndEverythingAppliesAfterwards(string restriction)
  {
    ScreenTimeRules AllDay(ScheduleKind kind) => new()
    {
      BedtimeOn = true,
      SchoolTimeOn = true,
      Windows = [.. Enum.GetValues<DayOfWeek>().Select(d => new WeeklyWindow(kind, d, new(19, 0), new(23, 30)))],
    };
    var known = restriction switch
    {
      "bedtime" => new KnownRules(AllDay(ScheduleKind.Bedtime), At(20, 12)),
      "school time" => new(AllDay(ScheduleKind.SchoolTime), At(20, 12)),
      "daily limit" => new(new() { DailyLimits = Enum.GetValues<DayOfWeek>().ToDictionary(d => d, _ => 60) }, At(20, 12)),
      "an older lock" => new(new() { Action = new ParentAction.Lock(At(20, 19)) }, At(20, 12)),
      _ => new KnownRules(new(), At(18, 12)).Failed(At(18, 13), needsParent: true),
    };
    AccessDecision On(KnownRules rules, DateTimeOffset now) => Policy.Evaluate(rules, Periods, new(TimeSpan.FromHours(1)), now);

    Assert.False(On(known, At(20, 21)).Allowed);
    var given = known with { Extra = Evening };
    Assert.Equal(new(true, AccessReason.ExtraTime, At(20, 23)), On(given, At(20, 21)));
    Assert.Equal(new(true, AccessReason.ExtraTime, At(20, 23)), On(given, At(20, 22, 59)));
    Assert.Equal(On(known, At(20, 23)), On(given, At(20, 23)));
    Assert.False(On(given, At(20, 23)).Allowed);
  }

  /// <summary>The parent locks on purpose after giving extra time, but has to be able to give it when it is locked already.</summary>
  [Fact]
  public void OnlyALockThatIsNewer_EndsExtraTime()
  {
    Assert.Equal(AccessReason.ExtraTime, Evaluate(WithExtra(new ParentAction.Lock(At(20, 19, 59))), At(20, 21)).Reason);
    Assert.Equal(AccessReason.ExtraTime, Evaluate(WithExtra(new ParentAction.Lock(At(20, 20))), At(20, 21)).Reason);
    Assert.Equal(new(false, AccessReason.LockedByParent, null), Evaluate(WithExtra(new ParentAction.Lock(At(20, 20, 1))), At(20, 21)));
  }

  /// <summary>Unlocking again brings it back, and neither an unlock nor bonus time makes it shorter.</summary>
  [Fact]
  public void AnUnlockAndBonusTime_LeaveExtraTimeAlone()
  {
    Assert.Equal(new(true, AccessReason.ExtraTime, At(20, 23)), Evaluate(WithExtra(new ParentAction.Unlock(At(20, 21))), At(20, 22)));
    var bonus = WithExtra(new ParentAction.Bonus(At(20, 21), TimeSpan.FromHours(3)));
    Assert.Equal(new(true, AccessReason.ExtraTime, At(20, 23)), Evaluate(bonus, At(20, 22)));
    Assert.Equal(new(true, AccessReason.BonusTime, At(21, 0)), Evaluate(bonus, At(20, 23)));
  }

  [Fact]
  public void TheDayOfTheLimit_BeginsAtItsHour()
  {
    var rules = new ScreenTimeRules { LimitResetsAt = new(6, 0) };

    Assert.Equal(At(20, 6), Policy.LimitDayStart(rules, At(20, 6)));
    Assert.Equal(At(20, 6), Policy.LimitDayStart(rules, At(21, 5, 59)));
  }
}
