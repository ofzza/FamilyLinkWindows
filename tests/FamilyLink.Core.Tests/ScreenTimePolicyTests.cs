namespace FamilyLink.Core.Tests;

public sealed class ScreenTimePolicyTests
{
  private static readonly TimeZoneInfo Zagreb = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zagreb");
  private static readonly ScreenTimePolicy Policy = new(Zagreb);
  private static readonly ScreenTimeUsage Unused = new(TimeSpan.Zero);

  // Friday 25 December 2026 is the reference day.
  private static readonly ScreenTimeRules Rules = new()
  {
    BedtimeOn = true,
    SchoolTimeOn = true,
    Windows =
    [
      new(ScheduleKind.Bedtime, DayOfWeek.Thursday, new(21, 30), new(6, 0)),
      new(ScheduleKind.Bedtime, DayOfWeek.Friday, new(22, 0), new(8, 30)),
      new(ScheduleKind.SchoolTime, DayOfWeek.Friday, new(7, 20), new(15, 0)),
      new(ScheduleKind.SchoolTime, DayOfWeek.Saturday, new(8, 0), new(15, 0), Enabled: false),
    ],
  };

  private static DateTimeOffset At(int day, int hour, int minute = 0, int month = 12)
  {
    var local = new DateTime(2026, month, day, hour, minute, 0);
    return new(local, Zagreb.GetUtcOffset(local));
  }

  private static ScreenTimeUsage Used(int minutes, DateTimeOffset? reachedAt = null) => new(TimeSpan.FromMinutes(minutes), reachedAt);

  private static void Expect(AccessDecision actual, bool allowed, AccessReason reason, DateTimeOffset? until) =>
    Assert.Equal(new AccessDecision(allowed, reason, until), actual);

  [Fact]
  public void Holiday_with_schedules_off_and_no_limit_is_unrestricted() =>
    Expect(Policy.Evaluate(Rules with { BedtimeOn = false, SchoolTimeOn = false }, Used(500), At(25, 11)),
      true, AccessReason.NoRestriction, null);

  [Fact]
  public void School_time_blocks_until_it_ends() =>
    Expect(Policy.Evaluate(Rules, Unused, At(25, 11)), false, AccessReason.SchoolTime, At(25, 15));

  [Fact]
  public void Window_ends_exactly_at_its_end() =>
    Expect(Policy.Evaluate(Rules, Unused, At(25, 15)), true, AccessReason.NoRestriction, At(25, 22));

  [Theory]
  [InlineData(25, 22, 0)]
  [InlineData(26, 0, 0)]
  [InlineData(26, 8, 29)]
  public void Bedtime_runs_past_midnight(int day, int hour, int minute) =>
    Expect(Policy.Evaluate(Rules, Unused, At(day, hour, minute)), false, AccessReason.Bedtime, At(26, 8, 30));

  [Fact]
  public void Weekday_that_is_off_does_not_block() =>
    Assert.True(Policy.Evaluate(Rules, Unused, At(26, 10)).Allowed);

  [Fact]
  public void Schedule_can_be_off_for_one_date_only()
  {
    var rules = Rules with { ScheduleChanges = [new(ScheduleKind.SchoolTime, new(2026, 12, 25), On: false)] };
    Assert.True(Policy.Evaluate(rules, Unused, At(25, 11)).Allowed);
    Assert.Equal(AccessReason.SchoolTime, Policy.Evaluate(rules, Unused, At(1, 11, month: 1).AddYears(1)).Reason);
  }

  [Fact]
  public void Schedule_can_be_on_for_one_date_with_other_hours()
  {
    var rules = Rules with
    {
      BedtimeOn = false,
      ScheduleChanges = [new(ScheduleKind.Bedtime, new(2026, 12, 26), On: true, new(20, 0), new(7, 0))],
    };
    Assert.True(Policy.Evaluate(rules, Unused, At(25, 23)).Allowed);
    Expect(Policy.Evaluate(rules, Unused, At(26, 21)), false, AccessReason.Bedtime, At(27, 7));
  }

  [Fact]
  public void Daily_limit_allows_until_time_runs_out()
  {
    var rules = new ScreenTimeRules { DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 90 } };
    Expect(Policy.Evaluate(rules, Used(60), At(25, 16)), true, AccessReason.NoRestriction, At(25, 16, 30));
    Expect(Policy.Evaluate(rules, Used(90), At(25, 16)), false, AccessReason.DailyLimitReached, At(26, 0));
  }

  [Fact]
  public void Bedtime_comes_first_when_it_starts_before_the_limit_runs_out()
  {
    var rules = Rules with { DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 90 } };
    Expect(Policy.Evaluate(rules, Used(0), At(25, 21)), true, AccessReason.NoRestriction, At(25, 22));
  }

  [Fact]
  public void Limit_day_changes_at_the_reset_time()
  {
    var rules = new ScreenTimeRules
    {
      LimitResetsAt = new(6, 0),
      DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 90 },
    };
    Expect(Policy.Evaluate(rules, Used(90), At(26, 1)), false, AccessReason.DailyLimitReached, At(26, 6));
    Assert.True(Policy.Evaluate(rules, Used(90), At(26, 6)).Allowed);
  }

  [Fact]
  public void Limit_for_one_date_replaces_the_weekly_one()
  {
    var rules = new ScreenTimeRules
    {
      DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 90 },
      DailyLimitChanges = new Dictionary<DateOnly, int?> { [new(2026, 12, 25)] = 0 },
    };
    Assert.Equal(AccessReason.DailyLimitReached, Policy.Evaluate(rules, Unused, At(25, 11)).Reason);
    Assert.True(Policy.Evaluate(rules, Unused, At(1, 11, month: 1).AddYears(1)).Allowed);
  }

  [Fact]
  public void No_limit_for_one_date_replaces_the_weekly_one()
  {
    var rules = new ScreenTimeRules
    {
      DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 90 },
      DailyLimitChanges = new Dictionary<DateOnly, int?> { [new(2026, 12, 25)] = null },
    };
    Expect(Policy.Evaluate(rules, Used(200), At(25, 11)), true, AccessReason.NoRestriction, null);
    Assert.Null(Policy.TimeLeft(rules, Used(200), At(25, 11)));
  }

  [Fact]
  public void A_day_without_any_time_is_known_the_day_before()
  {
    var rules = new ScreenTimeRules { LimitResetsAt = new(6, 0), DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 90, [DayOfWeek.Saturday] = 0 } };
    Expect(Policy.Evaluate(rules, Used(0), At(25, 18)), true, AccessReason.NoRestriction, At(25, 19, 30));
    Expect(Policy.Evaluate(rules, Used(0), At(26, 5, 30)), true, AccessReason.NoRestriction, At(26, 6));
  }

  [Fact]
  public void Time_left_ends_with_the_limit_or_an_unlock()
  {
    var rules = new ScreenTimeRules { DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 90 } };
    Assert.Equal(TimeSpan.FromMinutes(30), Policy.TimeLeft(rules, Used(60), At(25, 16)));
    Assert.Equal(TimeSpan.Zero, Policy.TimeLeft(rules, Used(100), At(25, 16)));
    var unlocked = rules with { Action = new ParentAction.Unlock(At(25, 15)) };
    Assert.Null(Policy.TimeLeft(unlocked, Used(100) with { LimitReachedAt = At(25, 14) }, At(25, 16)));
    Assert.Equal(TimeSpan.Zero, Policy.TimeLeft(unlocked, Used(100) with { LimitReachedAt = At(25, 15, 30) }, At(25, 16)));
  }

  [Fact]
  public void Lock_wins_and_has_no_end() =>
    Expect(Policy.Evaluate(new() { Action = new ParentAction.Lock(At(25, 10)) }, Unused, At(25, 11)),
      false, AccessReason.LockedByParent, null);

  [Fact]
  public void Bonus_overrules_restrictions_until_it_ends()
  {
    var rules = Rules with { Action = new ParentAction.Bonus(At(25, 22, 30), TimeSpan.FromMinutes(30)) };
    Expect(Policy.Evaluate(rules, Unused, At(25, 22, 45)), true, AccessReason.BonusTime, At(25, 23));
    Assert.Equal(AccessReason.Bedtime, Policy.Evaluate(rules, Unused, At(25, 23)).Reason);
  }

  [Fact]
  public void Unlock_lifts_the_running_restriction_but_not_the_next()
  {
    var rules = Rules with { Action = new ParentAction.Unlock(At(25, 11)) };
    Expect(Policy.Evaluate(rules, Unused, At(25, 12)), true, AccessReason.NoRestriction, At(25, 22));
    Assert.Equal(AccessReason.Bedtime, Policy.Evaluate(rules, Unused, At(25, 22)).Reason);
  }

  [Fact]
  public void Unlock_lifts_a_limit_only_if_it_was_already_reached()
  {
    var rules = new ScreenTimeRules
    {
      DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 90 },
      Action = new ParentAction.Unlock(At(25, 12)),
    };
    Assert.True(Policy.Evaluate(rules, Used(90, At(25, 11)), At(25, 13)).Allowed);
    Assert.False(Policy.Evaluate(rules, Used(90, At(25, 13)), At(25, 14)).Allowed);
  }

  [Fact]
  public void Hours_follow_the_clock_across_the_change_to_summer_time()
  {
    // The clocks go forward at 02:00 on Sunday 29 March 2026.
    var rules = new ScreenTimeRules
    {
      BedtimeOn = true,
      Windows = [new(ScheduleKind.Bedtime, DayOfWeek.Saturday, new(22, 0), new(7, 30))],
    };
    var decision = Policy.Evaluate(rules, Unused, At(28, 23, month: 3));
    Assert.Equal(new DateTimeOffset(2026, 3, 29, 7, 30, 0, TimeSpan.FromHours(2)), decision.Until);
  }

  [Fact]
  public void The_daily_limit_is_the_one_of_the_day_that_has_not_been_reset_yet()
  {
    var rules = Rules with
    {
      LimitResetsAt = new(4, 0),
      DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 60, [DayOfWeek.Saturday] = 90 },
      DailyLimitChanges = new Dictionary<DateOnly, int?> { [new(2026, 12, 26)] = 30 },
    };

    Assert.Equal(TimeSpan.FromMinutes(60), Policy.DailyLimit(rules, At(26, 3)));
    Assert.Equal(TimeSpan.FromMinutes(30), Policy.DailyLimit(rules, At(26, 4)));
    Assert.Null(Policy.DailyLimit(rules, At(27, 12)));
  }
}
