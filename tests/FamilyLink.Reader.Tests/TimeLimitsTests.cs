using System.Text.Json.Nodes;
using FamilyLink.Core;
using static FamilyLink.Reader.Tests.Answers;

namespace FamilyLink.Reader.Tests;

public sealed class TimeLimitsTests
{
  private static readonly DateOnly Friday = new(2026, 12, 25);

  private static ScreenTimeRules Phones(JsonNode weekly, JsonNode? applied = null, DateTimeOffset? now = null) => Read(weekly, applied, now)[Phone];

  private static void NotUnderstood(string place, Action read)
  {
    var problem = Assert.Throws<FamilyLinkException>(read);
    Assert.Equal(ReadProblem.NotUnderstood, problem.Problem);
    Assert.Contains($" {place} ", problem.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void WeeklyRules_AreRead()
  {
    var rules = Phones(Weekly());

    Assert.True(rules.BedtimeOn);
    Assert.True(rules.SchoolTimeOn);
    Assert.Equal(
      [
        new(ScheduleKind.Bedtime, DayOfWeek.Thursday, new(21, 30), new(6, 0)),
        new(ScheduleKind.Bedtime, DayOfWeek.Friday, new(22, 0), new(8, 30)),
        new(ScheduleKind.Bedtime, DayOfWeek.Saturday, new(23, 0), new(0, 0), Enabled: false),
        new(ScheduleKind.SchoolTime, DayOfWeek.Friday, new(7, 20), new(15, 0)),
      ], rules.Windows);
    Assert.Equal([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday], rules.DailyLimits.Keys.Order());
    Assert.All(rules.DailyLimits.Values, minutes => Assert.Equal(120, minutes));
    Assert.Equal(new(4, 0), rules.LimitResetsAt);
    Assert.Empty(rules.ScheduleChanges);
    Assert.Empty(rules.DailyLimitChanges);
    Assert.Null(rules.Action);
  }

  [Fact]
  public void SwitchedOffSchedules_AreOff_AlthoughTheirHoursStay()
  {
    var weekly = Weekly();
    weekly[1]![5]![0]![2] = 1;
    weekly[1]![5]![1]![2] = 1;
    weekly[1]![1]![0]![0] = 1;

    var rules = Phones(weekly);

    Assert.False(rules.BedtimeOn);
    Assert.False(rules.SchoolTimeOn);
    Assert.Equal(4, rules.Windows.Count);
    Assert.Empty(rules.DailyLimits);
    // The device still names the last limit then. See AGENTS.md › Family Link keeps listing schedules as on.
    Assert.Empty(rules.DailyLimitChanges);
  }

  [Fact]
  public void AnAccountThatNeverUsedLimits_HasNone()
  {
    var weekly = Weekly();
    weekly[1]![0] = null;
    weekly[1]![1] = null;
    weekly[1]![2] = null;
    weekly[1]![5]![0]![2] = 1;
    weekly[1]![5]![1]![2] = 1;

    var rules = Phones(weekly);

    Assert.Empty(rules.Windows);
    Assert.Empty(rules.DailyLimits);
    Assert.Equal(TimeOnly.MinValue, rules.LimitResetsAt);
  }

  /// <summary>Newer accounts use other keys, so the id of the switch counts first.</summary>
  [Theory]
  [InlineData("CAMQBSI", Bedtime, ScheduleKind.Bedtime)]
  [InlineData("55555555-5555-4555-8555-555555555555", SchoolTime, ScheduleKind.SchoolTime)]
  [InlineData("CAEQBQ", null, ScheduleKind.Bedtime)]
  [InlineData("CAMQBQ", null, ScheduleKind.SchoolTime)]
  public void TheKindOfAnEntry_ComesFromItsSwitch_OrElseFromItsKey(string key, string? id, ScheduleKind kind)
  {
    var weekly = Weekly();
    var row = weekly[1]![0]![1]![2]!;
    row[0] = key;
    row[7] = id;

    Assert.Equal(kind, Phones(weekly).Windows[2].Kind);
  }

  [Theory]
  [InlineData("""[1, [22], [8, 30], "CAEQBQ"]""", ScheduleKind.Bedtime, false, "22:00", "08:30")]
  [InlineData("""[2, [23, 15], [7], "CAEQBQ"]""", ScheduleKind.Bedtime, true, "23:15", "07:00")]
  [InlineData($"""[2, [17], [23, 59], null, [5, "{SchoolTime}"]]""", ScheduleKind.SchoolTime, true, "17:00", "23:59")]
  [InlineData($"""[1, null, null, null, [5, "{Bedtime}"]]""", ScheduleKind.Bedtime, false, null, null)]
  public void AChangeForToday_IsRead(string change, ScheduleKind kind, bool on, string? start, string? end)
  {
    static TimeOnly? Time(string? text) => text is null ? null : TimeOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    var rules = Phones(Weekly(Change(At(25, 17), change)));

    Assert.Equal([new(kind, Friday, on, Time(start), Time(end))], rules.ScheduleChanges);
  }

  /// <summary>Some accounts have keys of their own, which only their weekly entries explain.</summary>
  [Fact]
  public void AChange_FindsItsDayThroughTheKeyOfTheWeeklyEntry()
  {
    var weekly = Weekly(Change(At(25, 17), """[1, [22], [8, 30], "own-key"]"""));
    weekly[1]![0]![1]![1]![0] = "own-key";

    Assert.Equal([new(ScheduleKind.Bedtime, Friday, false, new(22, 0), new(8, 30))], Phones(weekly).ScheduleChanges);
  }

  /// <summary>Google keeps all of them, in no particular order.</summary>
  [Fact]
  public void TheNewestChange_CountsLast_AndOldOnesAreIgnored()
  {
    var rules = Phones(Weekly(
      Change(At(25, 17), """[1, [22], [8, 30], "CAEQBQ"]"""),
      Change(At(18, 17), """[2, [20], [8, 30], "CAEQBQ"]"""),
      Change(At(25, 16), """[2, [21], [8, 30], "CAEQBQ"]""")));

    Assert.Equal([true, false], rules.ScheduleChanges.Select(c => c.On));
    Assert.All(rules.ScheduleChanges, c => Assert.Equal(Friday, c.Date));
  }

  /// <summary>Otherwise the PC would lock at midnight, although the parent has switched off this night's bedtime.</summary>
  [Theory]
  [InlineData(25, 21)]
  [InlineData(26, 0)]
  public void AChangeToLastNightsBedtime_StillCountsAfterMidnight(int day, int hour)
  {
    var rules = Phones(Weekly(Change(At(day, hour), """[1, [22], [8, 30], "CAEQBQ"]""")), now: At(26, 1));

    Assert.Equal(Friday, Assert.Single(rules.ScheduleChanges).Date);
    Assert.True(new ScreenTimePolicy(Zagreb).Evaluate(rules, new(TimeSpan.Zero), At(26, 1)).Allowed);
  }

  [Theory]
  [InlineData(1)]
  [InlineData(7)]
  public void ALock_IsRead_WithItsTime(int type) => Assert.Equal(new ParentAction.Lock(At(25, 17)), Phones(Weekly(), Applied(Action(type, At(25, 17)))).Action);

  /// <summary>3 is what the app sends when a parent unlocks during bedtime.</summary>
  [Theory]
  [InlineData(3)]
  [InlineData(4)]
  public void AnUnlock_IsRead(int type) =>
    Assert.Equal(new ParentAction.Unlock(At(25, 17)), Phones(Weekly(), Applied(Action(type, At(25, 17)))).Action);

  [Fact]
  public void BonusTime_IsRead_ForAndroidAndChromebooks()
  {
    var bonus = new ParentAction.Bonus(At(25, 17), TimeSpan.FromMinutes(45));

    Assert.Equal(bonus, Phones(Weekly(), Applied(AndroidBonus(At(25, 17), 45))).Action);
    Assert.Equal(bonus, Phones(Weekly(), Applied(ChromebookBonus(At(25, 17), 45))).Action);
  }

  [Fact]
  public void WhatAParentDidToOneDevice_DoesNotApplyToAnother() =>
    Assert.Null(Read(Weekly(), Applied(Action(1, At(25, 17))))[Tablet].Action);

  /// <summary>The same with the weekly limits switched off.</summary>
  private static System.Text.Json.Nodes.JsonNode WithoutWeeklyLimits(params System.Text.Json.Nodes.JsonNode[] changes)
  {
    var weekly = Weekly(changes);
    weekly[1]![1]![0]![0] = 1;
    return weekly;
  }

  [Fact]
  public void AnotherLimitToday_ReplacesTheWeeklyOne_OnThatDeviceOnly()
  {
    var devices = Read(Weekly(LimitChange(At(25, 15), 30)), Applied(phoneLimit: 30, limitChanged: At(25, 15)));

    Assert.Equal(new(Friday, 30), Assert.Single(devices[Phone].DailyLimitChanges));
    Assert.Empty(devices[Tablet].DailyLimitChanges);
  }

  /// <summary>Each further change adds another one, and the last one counts.</summary>
  [Fact]
  public void ALimitForTodayOnly_WorksWithoutWeeklyOnes_AndTheNewestCounts()
  {
    var rules = Phones(WithoutWeeklyLimits(LimitChange(At(25, 16), 45), LimitChange(At(25, 15), 30)), Applied(phoneLimit: 45, limitChanged: At(25, 16)));

    Assert.Empty(rules.DailyLimits);
    Assert.Equal(new(Friday, 45), Assert.Single(rules.DailyLimitChanges));
  }

  /// <summary>Newer accounts use other keys, which only the weekly limits explain, also while those are off.</summary>
  [Fact]
  public void AnotherKey_IsFoundAmongTheWeeklyLimits()
  {
    const string key = "77777777-7777-4777-8777-777777777777";
    var weekly = WithoutWeeklyLimits(LimitChange(At(25, 15), 60, key: key));
    weekly[1]![1]![0]![2]![4]![0] = key;

    Assert.Equal(new(Friday, 60), Assert.Single(Phones(weekly, Applied(phoneLimit: 60, limitChanged: At(25, 15))).DailyLimitChanges));
  }

  [Fact]
  public void AnUnknownKey_IsNotUnderstood()
  {
    var e = Assert.Throws<FamilyLinkException>(() => Read(Weekly(LimitChange(At(25, 15), 60, key: "unknown"))));

    Assert.Contains("timeLimit[1][2][0][11][2]", e.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void ALimitThatIsSwitchedOffForToday_IsNoLimit()
  {
    var applied = Applied();
    applied[1]![0]![5] = null;

    var rules = Phones(Weekly(LimitChange(At(25, 15), 30), LimitChange(At(25, 16), 30, on: false)), applied);

    Assert.Equal(new(Friday, null), Assert.Single(rules.DailyLimitChanges));
  }

  /// <summary>The day of the limit begins at 04:00 here, so Thursday's still applies at night, and is over after that.</summary>
  [Theory]
  [InlineData(3, 1)]
  [InlineData(5, 0)]
  public void ALimitOfYesterday_AppliesUntilTheNextDayBegins(int hour, int expected)
  {
    var rules = Read(Weekly(LimitChange(At(24, 20), 30, key: "CAEQBA")), Applied(), At(25, hour))[Phone];

    Assert.Equal(expected, rules.DailyLimitChanges.Count(c => c is { Key: { Day: 24 }, Value: 30 }));
    Assert.Equal(expected, rules.DailyLimitChanges.Count);
  }

  /// <summary>Otherwise the PC would follow another limit than the device, and nobody would notice.</summary>
  [Fact]
  public void ALimitThatOnlyTheDeviceNames_IsNotUnderstood()
  {
    void Refuse(System.Text.Json.Nodes.JsonNode weekly, System.Text.Json.Nodes.JsonNode applied) =>
      Assert.Equal(ReadProblem.NotUnderstood, Assert.Throws<FamilyLinkException>(() => Read(weekly, applied)).Problem);

    Refuse(Weekly(), Applied(phoneLimit: 30, limitChanged: At(25, 15)));
    Refuse(WithoutWeeklyLimits(), Applied(phoneLimit: 30, limitChanged: At(25, 15)));
    Refuse(Weekly(LimitChange(At(25, 15), 30)), Applied(phoneLimit: 45, limitChanged: At(25, 16)));
    // Before 04:00, the day before is still today.
    Assert.Empty(Phones(WithoutWeeklyLimits(), Applied(phoneLimit: 30, limitChanged: At(25, 3))).DailyLimitChanges);
  }

  [Fact]
  public void AChildWithoutDevices_HasNoRules() => Assert.Empty(Read(Weekly(), new JsonArray(null, null)));

  [Fact]
  public void SomethingNew_IsNotUnderstood()
  {
    NotUnderstood("appliedTimeLimits[1][0][0][2]", () => Read(Weekly(), Applied(Action(11, At(25, 17)))));
    NotUnderstood("timeLimit[1][2][0][2]", () => Read(Weekly(Change(At(25, 17), """[1, [22], [8, 30], "CAEQBQ"]""", type: 11))));

    var thirdSchedule = Weekly();
    thirdSchedule[1]![5]!.AsArray().Add(JsonNode.Parse("""["66666666-6666-4666-8666-666666666666", 3, 2, ["1790000000"]]"""));
    NotUnderstood("timeLimit[1][5][2][1]", () => Read(thirdSchedule));

    var otherSwitch = Weekly();
    otherSwitch[1]![0]![1]![0]![7] = "66666666-6666-4666-8666-666666666666";
    NotUnderstood("timeLimit[1][0][1][0][7]", () => Read(otherSwitch));
  }

  [Fact]
  public void AScheduleThatIsOn_NeedsHours()
  {
    var weekly = Weekly();
    weekly[1]![0]![1]!.AsArray().RemoveAt(3);

    NotUnderstood("timeLimit[1][0][1]", () => Read(weekly));
  }

  [Fact]
  public void AMissingSwitch_IsNotUnderstood()
  {
    var weekly = Weekly();
    weekly[1]![5]!.AsArray().RemoveAt(0);

    NotUnderstood("timeLimit[1][5]", () => Read(weekly));
  }

  /// <summary>The message can end up in a log, or in a report on GitHub.</summary>
  [Fact]
  public void TheProblem_NeverShowsWhatWasInTheAnswer()
  {
    var weekly = Weekly();
    weekly[1]![0]![1]![0]![1] = "something personal";

    Assert.DoesNotContain("personal", Assert.Throws<FamilyLinkException>(() => Read(weekly)).ToString(), StringComparison.Ordinal);
  }
}
