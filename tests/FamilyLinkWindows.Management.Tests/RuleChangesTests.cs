using FamilyLink.Core;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>Following a device, and going back to the PC.</summary>
public sealed class RuleChangesTests
{
  /// <summary>Bedtime and a limit are on. School time is off, and has hours anyway, as Google keeps them.</summary>
  private static readonly ScreenTimeRules Last = new()
  {
    BedtimeOn = true,
    Windows =
    [
      .. Week<int>.AllDays.Select(d => new WeeklyWindow(ScheduleKind.Bedtime, d, new(20, 0), new(6, 30))),
      new(ScheduleKind.SchoolTime, DayOfWeek.Monday, new(8, 0), new(13, 0)),
      new(ScheduleKind.SchoolTime, DayOfWeek.Sunday, new(8, 0), new(13, 0), Enabled: false),
    ],
    DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Saturday] = 180, [DayOfWeek.Sunday] = 0 },
    Action = new ParentAction.Lock(At(12)),
  };

  private static readonly Assignment Everything = RuleChanges.Follow(new(AnasPhone.Account), AnasPhone.Follows!, usesEverything: true);

  private static (Source, string) Of(Assignment assignment, RuleKind rule) => (assignment.SourceOf(rule), assignment.OnPc(rule));

  [Fact]
  public void FollowingADevice_ChangesTheSources_OnlyWithAYes()
  {
    var no = RuleChanges.Follow(OnPc, AnasPhone.Follows!, usesEverything: false);
    Assert.Equal(OnPc with { Follows = AnasPhone.Follows }, no);
    Assert.False(no.TakesFromFamilyLink);

    var yes = RuleChanges.Follow(OnPc, AnasPhone.Follows!, usesEverything: true);
    Assert.All(Enum.GetValues<RuleKind>(), r => Assert.Equal((Source.FamilyLink, OnPc.OnPc(r)), Of(yes, r)));
    Assert.True(yes.FamilyLinkActions);
  }

  /// <summary>Nothing changes for the child: what applied before still does, and what was off stays off.</summary>
  [Fact]
  public void WithoutFamilyLink_EverythingStaysAsItWasThereLast()
  {
    var moved = RuleChanges.StopFollowing(Everything, Last, _ => false);

    Assert.Equal((Source.Pc, "daily 20:00-06:30"), Of(moved, RuleKind.Bedtime));
    Assert.Equal((Source.Off, "mon 08:00-13:00"), Of(moved, RuleKind.SchoolTime));
    Assert.Equal((Source.Pc, "sat 3h, sun 0m"), Of(moved, RuleKind.DailyLimit));
    Assert.Equal((null, false, Last.Action), (moved.Follows, moved.FamilyLinkActions, moved.ParentAction));
    var (before, after) = (RuleSources.Combine(Everything, new(Last, At(17)), new(6, 0), At(18)).Rules, RuleSources.Combine(moved, null, new(6, 0), At(18)).Rules);
    Assert.Equal((before.BedtimeOn, before.SchoolTimeOn, before.Action), (after.BedtimeOn, after.SchoolTimeOn, after.Action));
    Assert.Equal(before.DailyLimits, after.DailyLimits);
  }

  /// <summary>Only what comes from Family Link moves.</summary>
  [Fact]
  public void WhatWasSetOnThePC_StaysAsItIs()
  {
    var mixed = OnPc.WithSource(RuleKind.DailyLimit, Source.FamilyLink) with { Follows = AnasPhone.Follows, ParentAction = new ParentAction.Unlock(At(11)) };

    var moved = RuleChanges.StopFollowing(mixed, Last, _ => false);

    Assert.Equal((Source.Pc, "daily 21:30-07:00"), Of(moved, RuleKind.Bedtime));
    Assert.Equal((Source.Pc, "sat 3h, sun 0m"), Of(moved, RuleKind.DailyLimit));
    // The lock there did not count, so it must not begin to count now.
    Assert.Equal(new ParentAction.Unlock(At(11)), moved.ParentAction);
  }

  [Fact]
  public void WhenOtherHoursWereEnteredBefore_AParentDecides()
  {
    var before = OnPc.WithSource(RuleKind.Bedtime, Source.FamilyLink).WithSource(RuleKind.DailyLimit, Source.FamilyLink) with { Follows = AnasPhone.Follows };

    Assert.True(RuleChanges.HasOtherHours(before, RuleKind.Bedtime, Last));
    Assert.Equal("daily 20:00-06:30", RuleChanges.MoveToPc(before, RuleKind.Bedtime, Last, keepsPc: false).OnPc(RuleKind.Bedtime));
    Assert.Equal("daily 21:30-07:00", RuleChanges.MoveToPc(before, RuleKind.Bedtime, Last, keepsPc: true).OnPc(RuleKind.Bedtime));
    var moved = RuleChanges.StopFollowing(before, Last, rule => rule == RuleKind.DailyLimit);
    Assert.Equal(("daily 20:00-06:30", "daily 2h"), (moved.OnPc(RuleKind.Bedtime), moved.OnPc(RuleKind.DailyLimit)));
  }

  /// <summary>A question without two different answers would only confuse.</summary>
  [Fact]
  public void WithNothingToLose_NobodyIsAsked()
  {
    var bedtime = Everything.WithOnPc(RuleKind.Bedtime, "daily 21:30-07:00");

    Assert.False(RuleChanges.HasOtherHours(Everything, RuleKind.Bedtime, Last));
    Assert.False(RuleChanges.HasOtherHours(Everything.WithOnPc(RuleKind.Bedtime, "daily 20:00-06:30"), RuleKind.Bedtime, Last));
    Assert.False(RuleChanges.HasOtherHours(bedtime, RuleKind.Bedtime, null));
    Assert.False(RuleChanges.HasOtherHours(bedtime, RuleKind.Bedtime, Last with { Windows = [] }));
    Assert.False(RuleChanges.HasOtherHours(bedtime.WithSource(RuleKind.Bedtime, Source.Pc), RuleKind.Bedtime, Last));
    Assert.True(RuleChanges.HasOtherHours(bedtime, RuleKind.Bedtime, Last));
  }

  /// <summary>Deleting the sign-in must also work when Family Link was never read.</summary>
  [Fact]
  public void WithoutLastRules_WhatWasOnThePCApplies()
  {
    var moved = RuleChanges.StopFollowing(Everything.WithOnPc(RuleKind.Bedtime, "daily 21:30-07:00"), null, _ => false);

    Assert.Equal((Source.Pc, "daily 21:30-07:00"), Of(moved, RuleKind.Bedtime));
    Assert.Equal((Source.Pc, "none"), Of(moved, RuleKind.DailyLimit));
    Assert.Null(moved.ParentAction);
  }

  /// <summary>The settings can hold neither, so they could not be used any more after that.</summary>
  [Fact]
  public void WhatCannotBeEnteredOnThePC_IsTakenOverAsNearAsPossible()
  {
    var odd = Last with
    {
      Windows = [new(ScheduleKind.Bedtime, DayOfWeek.Friday, new(21, 0), new(21, 0))],
      DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 2000 },
    };

    var moved = RuleChanges.StopFollowing(Everything, odd, _ => false);

    Assert.Equal(("fri 21:00-20:59", "fri 24h"), (moved.OnPc(RuleKind.Bedtime), moved.OnPc(RuleKind.DailyLimit)));
  }

  [Fact]
  public void EndingTheUseOfFamilyLink_MovesEveryAccount()
  {
    var settings = new Settings { UseFamilyLink = true, TimeZone = Zagreb.Id, Assignments = [Everything, IvosPhone.WithOnPc(RuleKind.Bedtime, "daily 21:30-07:00")] };

    var ended = RuleChanges.StopUsingFamilyLink(settings, a => a.Account.Name == "kid" ? Last : null, (_, _) => false);

    Assert.False(ended.UseFamilyLink);
    Assert.False(ended.TakesFromFamilyLink);
    Assert.Equal(["daily 20:00-06:30", "daily 21:30-07:00"], ended.Assignments.Select(a => a.OnPc(RuleKind.Bedtime)));
    Assert.All(ended.Assignments, a => Assert.Null(a.Follows));
  }
}
