using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows.Tests;

public sealed class DryRunTests
{
  internal static readonly TimeZoneInfo Zagreb = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zagreb");
  internal static readonly Assignment AnasPhone = new(new("S-1-5-21-1-1-1-1001", "kid"), new("child-ana", "Ana"), new("ana-phone", "Phone 1"));
  private static readonly Assignment IvosPhone = new(new("S-1-5-21-1-1-1-1002", "ivo"), new("child-ivo", "Ivo"), new("ivo-phone", "Phone 3"));

  /// <summary>Bedtime on every day from 21:30 to 07:00, and school time from 08:00 to 13:00.</summary>
  private static readonly ScreenTimeRules Weekly = new()
  {
    BedtimeOn = true,
    SchoolTimeOn = true,
    Windows = [.. Enum.GetValues<DayOfWeek>().SelectMany(d => new WeeklyWindow[]
    {
      new(ScheduleKind.Bedtime, d, new(21, 30), new(7, 0)), new(ScheduleKind.SchoolTime, d, new(8, 0), new(13, 0)),
    })],
  };

  // Friday 25 December 2026
  internal static DateTimeOffset At(int hour, int minute = 0, int day = 25) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(1));

  private static string Describe(ScreenTimeRules rules, DateTimeOffset now) => new DecisionText(new(Zagreb), Zagreb).Describe(rules, now).Text;

  private static async Task<string[]> Read(FakeReader reader, DateTimeOffset now, params Assignment[] assignments)
  {
    var output = new StringWriter();
    await new DryRun(new Settings { Assignments = assignments }, reader, Zagreb, output).ReadAsync(now, TestContext.Current.CancellationToken);
    return Lines(output);
  }

  internal static string[] Lines(StringWriter output) => output.ToString().ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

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

    Assert.Equal("allowed until Sunday 21:00, then bedtime until Monday 07:00", Describe(onlySunday, At(18)));
  }

  /// <summary>It must not look as if it were applied, as the time on the PC is not counted yet.</summary>
  [Fact]
  public void TheDailyLimit_IsShown_ButDoesNotDecide()
  {
    var rules = new ScreenTimeRules { DailyLimitChanges = new Dictionary<DateOnly, int> { [new(2026, 12, 25)] = 0 } };

    Assert.Equal("allowed, and nothing is planned. Daily limit of 0 minutes, which is not applied yet", Describe(rules, At(18)));
  }

  [Fact]
  public async Task EachAccount_FollowsItsOwnDevice()
  {
    var reader = new FakeReader();
    reader.Rules["ana-phone"] = new() { Action = new ParentAction.Lock() };

    Assert.Equal(
      [
        "18:00  kid follows Phone 1: would lock: locked by a parent, until a parent unlocks it.",
        "18:00  ivo follows Phone 3: allowed, and nothing is planned.",
      ], await Read(reader, At(18), AnasPhone, IvosPhone));
  }

  /// <summary>Two accounts can belong to the same child, and Google should not be asked more often than needed.</summary>
  [Fact]
  public async Task AChild_IsOnlyReadOnce()
  {
    var reader = new FakeReader();

    Assert.Equal(2, (await Read(reader, At(18), AnasPhone, IvosPhone with { Child = AnasPhone.Child, FollowedDevice = new("ana-tablet", "Tablet 2") })).Length);
    Assert.Equal(["child-ana"], reader.Reads);
  }

  [Fact]
  public async Task AProblemWithOneChild_DoesNotStopTheOthers()
  {
    var reader = new FakeReader { Problem = new(ReadProblem.NotUnderstood, "Something has changed."), ProblemOnlyFor = "child-ana" };

    Assert.Equal(
      [
        "18:00  kid follows Phone 1: the rules cannot be read: Something has changed.",
        "18:00  ivo follows Phone 3: allowed, and nothing is planned.",
      ], await Read(reader, At(18), AnasPhone, IvosPhone));
  }

  [Fact]
  public async Task AnExpiredSignIn_SaysWhatToDo()
  {
    var reader = new FakeReader { Problem = new(ReadProblem.SignedOut, "The Google sign-in has expired.") };

    Assert.Equal(["18:00  kid follows Phone 1: the rules cannot be read: The Google sign-in has expired. Sign in with --setup."], await Read(reader, At(18), AnasPhone));
  }

  [Fact]
  public async Task ADeviceThatIsGone_IsReported()
  {
    var reader = new FakeReader();
    reader.Rules.Remove("ana-phone");

    Assert.Contains("does not list this device any more", Assert.Single(await Read(reader, At(18), AnasPhone)), StringComparison.Ordinal);
  }

  [Fact]
  public async Task WhatIsSwitchedOff_IsLeftOut()
  {
    var reader = new FakeReader();
    reader.Rules["ana-phone"] = Weekly with
    {
      Action = new ParentAction.Lock(),
      DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 60 },
      // Switches school time on by itself.
      ScheduleChanges = [new(ScheduleKind.SchoolTime, new(2026, 12, 25), true, new(17, 0), new(20, 0))],
    };
    async Task<string> With(Enforcement enforce) => Assert.Single(await Read(reader, At(18), AnasPhone with { Enforce = enforce }))["18:00  kid follows Phone 1: ".Length..];

    Assert.Equal("would lock: locked by a parent, until a parent unlocks it. Daily limit of 60 minutes, which is not applied yet.", await With(new()));
    Assert.Equal("allowed until 21:30, then bedtime until 07:00.", await With(new() { ParentLock = false, DailyLimit = false }));
    Assert.Equal("allowed, and nothing is planned.", await With(new() { ParentLock = false, DailyLimit = false, Bedtime = false }));
    Assert.Equal("would lock: school time until 20:00.", await With(new() { ParentLock = false, DailyLimit = false, SchoolTime = true }));
  }

  /// <summary>Bedtime starts between two reads, and must not wait for the next one.</summary>
  [Fact]
  public async Task ItReadsEveryFewMinutes_AndShowsWhatChangesInBetween()
  {
    var reader = new FakeReader();
    reader.Rules["ana-phone"] = Weekly;
    var output = new StringWriter();
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    var time = new FakeTime(At(21, 22), At(21, 34), stop);

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
      new DryRun(new() { Assignments = [AnasPhone] }, reader, Zagreb, output).RunAsync(time, stop.Token));

    Assert.Equal(
      [
        "Dry run: nothing is locked. The rules are read every 5 minutes. Press Ctrl+C to stop.",
        "21:22  kid follows Phone 1: allowed until 21:30, then bedtime until 07:00.",
        "21:27  kid follows Phone 1: allowed until 21:30, then bedtime until 07:00.",
        "21:30  kid follows Phone 1: would lock: bedtime until 07:00.",
        "21:32  kid follows Phone 1: would lock: bedtime until 07:00.",
      ], Lines(output));
    Assert.Equal(3, reader.Reads.Count);
  }

  /// <summary>A later change of another account must not hide it, in whichever order they are set up.</summary>
  [Fact]
  public async Task WithSeveralAccounts_TheEarliestChangeIsShownInTime()
  {
    var reader = new FakeReader();
    reader.Rules["ana-phone"] = Weekly;
    reader.Rules["ivo-phone"] = new() { BedtimeOn = true, Windows = [new(ScheduleKind.Bedtime, DayOfWeek.Friday, new(23, 0), new(7, 0))] };
    foreach (Assignment[] assignments in new[] { new[] { AnasPhone, IvosPhone }, [IvosPhone, AnasPhone] })
    {
      var output = new StringWriter();
      using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
      var time = new FakeTime(At(21, 27), At(21, 31), stop);

      await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
        new DryRun(new() { Assignments = assignments }, reader, Zagreb, output).RunAsync(time, stop.Token));

      Assert.Contains("21:30  kid follows Phone 1: would lock: bedtime until 07:00.", Lines(output));
    }
  }
}
