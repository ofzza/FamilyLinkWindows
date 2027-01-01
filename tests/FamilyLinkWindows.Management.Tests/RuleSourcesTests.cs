using System.Text.Json;
using FamilyLink.Core;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>What applies when each rule has a source of its own. The clock says 18:00 on a Friday.</summary>
public sealed class RuleSourcesTests
{
  private static readonly TimeOnly Six = new(6, 0);

  /// <summary>Everything is different from what is set on the PC, so that it shows where something comes from.</summary>
  private static readonly ScreenTimeRules Theirs = new()
  {
    BedtimeOn = true,
    SchoolTimeOn = true,
    Windows = [new(ScheduleKind.Bedtime, DayOfWeek.Friday, new(20, 0), new(6, 0)), new(ScheduleKind.SchoolTime, DayOfWeek.Friday, new(9, 0), new(14, 0))],
    ScheduleChanges = [new(ScheduleKind.Bedtime, new(2026, 12, 25), false), new(ScheduleKind.SchoolTime, new(2026, 12, 25), false)],
    DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 30 },
    DailyLimitChanges = new Dictionary<DateOnly, int?> { [new(2026, 12, 25)] = 45 },
    LimitResetsAt = new(4, 0),
    Action = new ParentAction.Lock(At(12)),
  };

  private static readonly Assignment Kid = new Assignment(AnasPhone.Account) { Follows = AnasPhone.Follows }
    .WithOnPc(RuleKind.Bedtime, "fri 21:30-07:00").WithOnPc(RuleKind.SchoolTime, "fri 08:00-13:00").WithOnPc(RuleKind.DailyLimit, "fri 2h");

  private static ScreenTimeRules Combine(Assignment assignment, ScreenTimeRules? theirs) => RuleSources.Combine(assignment, theirs is null ? null : new(theirs, At(17)), Six, At(18)).Rules;

  /// <summary>Every mix of sources, and each part of the result has to come from where it should, and from nowhere else.</summary>
  [Fact]
  public void EveryRule_ComesFromItsOwnSource()
  {
    var mixes = 0;
    foreach (var (bedtime, schoolTime) in from b in Enum.GetValues<Source>() from s in Enum.GetValues<Source>() select (b, s))
    {
      foreach (var (limit, actions) in from l in Enum.GetValues<Source>() from a in new[] { true, false } select (l, a))
      {
        mixes++;
        var kid = Kid.WithSource(RuleKind.Bedtime, bedtime).WithSource(RuleKind.SchoolTime, schoolTime).WithSource(RuleKind.DailyLimit, limit) with { FamilyLinkActions = actions };
        Assert.Equal(actions || bedtime == Source.FamilyLink || schoolTime == Source.FamilyLink || limit == Source.FamilyLink, kid.TakesFromFamilyLink);

        var rules = Combine(kid, Theirs);

        WeeklyWindow[] Expected(Source source, ScheduleKind kind, WeeklyWindow onPc) => source switch { Source.Off => [], Source.Pc => [onPc], _ => [Theirs.Windows.Single(w => w.Kind == kind)] };
        Assert.Equal(Expected(bedtime, ScheduleKind.Bedtime, new(ScheduleKind.Bedtime, DayOfWeek.Friday, new(21, 30), new(7, 0))), rules.Windows.Where(w => w.Kind == ScheduleKind.Bedtime));
        Assert.Equal(Expected(schoolTime, ScheduleKind.SchoolTime, new(ScheduleKind.SchoolTime, DayOfWeek.Friday, new(8, 0), new(13, 0))), rules.Windows.Where(w => w.Kind == ScheduleKind.SchoolTime));
        Assert.Equal((bedtime != Source.Off, schoolTime != Source.Off), (rules.BedtimeOn, rules.SchoolTimeOn));
        // What a parent changes for today in Family Link must not touch the hours of the PC.
        Assert.Equal((bedtime == Source.FamilyLink, schoolTime == Source.FamilyLink), (rules.ScheduleChanges.Any(c => c.Kind == ScheduleKind.Bedtime), rules.ScheduleChanges.Any(c => c.Kind == ScheduleKind.SchoolTime)));
        Assert.Equal(limit switch { Source.Off => null, Source.Pc => 120, _ => 30 }, rules.DailyLimits.TryGetValue(DayOfWeek.Friday, out var minutes) ? minutes : (int?)null);
        Assert.Equal(limit == Source.FamilyLink ? 1 : 0, rules.DailyLimitChanges.Count);
        Assert.Equal(limit == Source.FamilyLink ? new(4, 0) : Six, rules.LimitResetsAt);
        Assert.Equal(actions ? Theirs.Action : null, rules.Action);
      }
    }
    Assert.Equal(54, mixes);
  }

  [Fact]
  public void WhenEverythingComesFromFamilyLink_NothingIsLost()
  {
    var all = RuleChanges.Follow(new(AnasPhone.Account), AnasPhone.Follows!, usesEverything: true);

    Assert.Equal(JsonSerializer.Serialize(Theirs), JsonSerializer.Serialize(Combine(all, Theirs)));
  }

  /// <summary>Bedtime is off there, so its hours do not apply either.</summary>
  [Fact]
  public void WhatIsOffInFamilyLink_IsOffHere() =>
    Assert.False(Combine(Kid.WithSource(RuleKind.Bedtime, Source.FamilyLink), Theirs with { BedtimeOn = false }).BedtimeOn);

  [Fact]
  public void WhatWasNeverRead_IsMissing_AndTheRestApplies()
  {
    var rules = Combine(Kid.WithSource(RuleKind.DailyLimit, Source.FamilyLink) with { FamilyLinkActions = true }, null);

    Assert.Equal([new(21, 30), new(8, 0)], rules.Windows.Select(w => w.Start));
    Assert.Empty(rules.DailyLimits);
    Assert.Equal((null, Six), (rules.Action, rules.LimitResetsAt));
  }

  /// <summary>Only what comes from Family Link can get too old.</summary>
  [Fact]
  public void OnlyRulesFromFamilyLink_HaveAGracePeriod()
  {
    var failed = new KnownRules(Theirs, At(17)).Failed(At(17, 30), needsParent: true);

    Assert.Null(RuleSources.Combine(Kid, failed, Six, At(18)).FailingSince);
    var partly = RuleSources.Combine(Kid with { FamilyLinkActions = true }, failed, Six, At(18));
    Assert.Equal((At(17), At(17, 30), true), (partly.ReadAt, partly.FailingSince, partly.NeedsParent));
  }

  public static TheoryData<int, int, string> Actions => new()
  {
    // The hour on the PC, the hour in Family Link, and which of them counts.
    { 13, 12, "pc" },
    { 11, 12, "familyLink" },
    { 0, 12, "familyLink" },
    { 13, 0, "pc" },
    { 0, 0, "none" },
  };

  /// <summary>A parent who locks on the phone, and unlocks at the PC, or the other way round, always means the last one.</summary>
  [Theory]
  [MemberData(nameof(Actions))]
  public void OfSeveralLocksAndUnlocks_TheNewestCounts(int onPc, int there, string expected)
  {
    ParentAction? ours = onPc == 0 ? null : new ParentAction.Unlock(At(onPc));
    ParentAction? theirs = there == 0 ? null : new ParentAction.Lock(At(there));

    var action = Combine(Kid with { FamilyLinkActions = true, ParentAction = ours }, Theirs with { Action = theirs }).Action;

    Assert.Equal(expected switch { "pc" => ours, "familyLink" => theirs, _ => null }, action);
    Assert.Equal(ours, Combine(Kid with { ParentAction = ours }, Theirs with { Action = theirs }).Action);
  }

  private static ScreenTimePolicy Policy => new(Zagreb);

  private static AccessReason Decide(Assignment assignment, ParentAction? theirs, DateTimeOffset now, ExtraTime? extra = null)
  {
    var known = RuleSources.Combine(assignment with { FamilyLinkActions = true }, new(Theirs with { Action = theirs }, now), Six, now) with { Extra = extra };
    return Policy.Evaluate(known, new(null, null), new(TimeSpan.Zero), now).Reason;
  }

  /// <summary>The same as in Family Link: an unlock ends what restricts now, and a lock lasts.</summary>
  [Fact]
  public void AnUnlockOnThePC_LiftsWhatRestrictsNow_ButNotWhatBeginsLater()
  {
    var locked = Kid with { ParentAction = new ParentAction.Lock(At(18)) };
    var unlocked = Kid with { ParentAction = new ParentAction.Unlock(At(22)) };

    Assert.Equal(AccessReason.LockedByParent, Decide(locked, null, At(23, day: 29)));
    Assert.Equal(AccessReason.Bedtime, Decide(Kid, null, At(22)));
    Assert.Equal(AccessReason.NoRestriction, Decide(unlocked, null, At(22)));
    Assert.Equal(AccessReason.NoRestriction, Decide(unlocked, new ParentAction.Lock(At(21)), At(22)));
    Assert.Equal(AccessReason.Bedtime, Decide(unlocked, null, At(22).AddDays(7)));
  }

  [Fact]
  public void BonusTimeAndExtraTime_EndWithANewerLockOnThePC()
  {
    var bonus = new ParentAction.Bonus(At(17, 50), TimeSpan.FromHours(1));
    var extra = new ExtraTime(At(17, 50), At(20));

    Assert.Equal(AccessReason.BonusTime, Decide(Kid, bonus, At(18)));
    Assert.Equal(AccessReason.LockedByParent, Decide(Kid with { ParentAction = new ParentAction.Lock(At(17, 55)) }, bonus, At(18)));
    Assert.Equal(AccessReason.BonusTime, Decide(Kid with { ParentAction = new ParentAction.Lock(At(17, 45)) }, bonus, At(18)));
    Assert.Equal(AccessReason.ExtraTime, Decide(Kid, null, At(18), extra));
    Assert.Equal(AccessReason.ExtraTime, Decide(Kid with { ParentAction = new ParentAction.Lock(At(17, 45)) }, null, At(18), extra));
    Assert.Equal(AccessReason.LockedByParent, Decide(Kid with { ParentAction = new ParentAction.Lock(At(17, 55)) }, null, At(18), extra));
  }

  /// <summary>A child who is still up at midnight, or at the hour that a parent has chosen, is still in the day before.</summary>
  [Theory]
  [InlineData(6, 0, 30, 25)]
  [InlineData(6, 5, 59, 25)]
  [InlineData(6, 6, 0, 26)]
  [InlineData(0, 0, 30, 26)]
  [InlineData(4, 4, 0, 26)]
  public void TheDayOfALimitOnThePC_BeginsAtTheHourOfTheSettings(int begins, int hour, int minute, int expectedDay)
  {
    var settings = new Settings { TimeZone = Zagreb.Id, DayBegins = new(begins, 0), Assignments = [OnPc] };
    var decisions = new Decisions(settings, Zagreb, At(0), canLock: true);

    Assert.Equal((new(2026, 12, expectedDay), TimeSpan.FromHours(2)), decisions.FindLimit(OnPc, null, At(hour, minute, day: 26)));
  }

  /// <summary>The used time would otherwise start again from zero at the wrong hour.</summary>
  [Fact]
  public void ALimitFromFamilyLink_IsUnknownUntilItWasRead()
  {
    var decisions = new Decisions(new() { TimeZone = Zagreb.Id }, Zagreb, At(0), canLock: true);
    var kid = Kid.WithSource(RuleKind.DailyLimit, Source.FamilyLink);

    Assert.Null(decisions.FindLimit(kid, null, At(18)));
    // In the night before, as its own day begins at 04:00.
    Assert.Equal((new(2026, 12, 25), TimeSpan.FromMinutes(45)), decisions.FindLimit(kid, new(Theirs, At(17)), At(3, day: 26)));
  }
}
