using FamilyLink.Core;
using FamilyLinkWindows.Messages;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>Counting the time on the PC, and locking when it is used up, through real files.</summary>
public sealed class DailyLimitTests : IDisposable
{
  private static readonly string Kid = AnasPhone.Account.Id;
  private static readonly string Ivo = IvosPhone.Account.Id;
  private static readonly DateOnly Friday = new(2026, 12, 25);

  private readonly string _directory = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;
  private readonly FakeSessions _sessions = new();
  private readonly FakePrograms _programs = new();
  private readonly FakeLog _log = new();
  private readonly DataDirectory _data;
  private UsedTime _used;
  private DeciderLoop _decider;

  public DailyLimitTests()
  {
    _data = DataDirectory.OfReader(_directory, _directory);
    new Settings { TimeZone = Zagreb.Id, Assignments = [AnasPhone with { Lock = true }] }.Save(_data.SettingsFile);
    _used = null!;
    _decider = null!;
    Restart();
  }

  public void Dispose()
  {
    _data.Dispose();
    Directory.Delete(_directory, recursive: true);
  }

  /// <summary>Without saving anything first, as after a power cut.</summary>
  private void Restart()
  {
    _used = new(_sessions, new(_data.DeciderFile), _log);
    _decider = new(_data, _log, At(0), new(_sessions, _log), new(_sessions, _programs, _log), _used);
  }

  private static ScreenTimeRules Limit(int? minutes) => new()
  {
    LimitResetsAt = new(6, 0),
    DailyLimitChanges = minutes is null ? new Dictionary<DateOnly, int?>() : new() { [Friday] = minutes },
  };

  private void Report(ScreenTimeRules rules, DateTimeOffset at) => new LastRules(_data.LastRulesFile).Save(
    new[] { AnasPhone, IvosPhone }.ToDictionary(a => a, _ => new KnownRules(rules, at)), new(at, null, new Dictionary<Assignment, ReadFailure>()));

  /// <summary>
  /// Runs as the service does, with one look every five seconds. The kid signs in at the beginning. Returns when the kid was
  /// locked out first.
  /// </summary>
  private DateTimeOffset? Run(DateTimeOffset from, DateTimeOffset to, ScreenTimeRules? rules = null, params int[] signedIn)
  {
    DateTimeOffset? locked = null;
    foreach (var session in signedIn)
    {
      _sessions.InUse[session] = Kid;
    }
    for (var now = from; now < to; now = now.AddSeconds(1))
    {
      if ((now - from).Ticks % (5 * TimeSpan.TicksPerSecond) == 0)
      {
        // The reader keeps reporting, or the grace period would begin.
        if ((now - from).Ticks % (5 * TimeSpan.TicksPerMinute) == 0 && rules is not null)
        {
          Report(rules, now);
        }
        _decider.Look(now);
      }
      var before = _sessions.Disconnected.Count;
      _decider.Hold(now, TimeSpan.FromSeconds(1));
      locked ??= _sessions.Disconnected.Count > before ? now : null;
    }
    return locked;
  }

  private double Used(DateOnly? day = null, string? account = null) => Math.Round(_used.Look(account ?? Kid, day ?? Friday, null, At(12)).Used.TotalMinutes, 1);

  [Fact]
  public void WhenTheTimeIsUsedUp_ItLocks_UntilTheNextDayBegins()
  {
    Assert.Equal(At(18, 10), Run(At(18), At(18, 20), Limit(10), 1)!.Value, TimeSpan.FromSeconds(10));
    Assert.Equal(At(18, 20), Run(At(18, 20), At(18, 21), Limit(10), 1));
    Assert.Equal(At(5, 59, day: 26), Run(At(5, 59, day: 26), At(6, day: 26), Limit(10), 1));
    Assert.Null(Run(At(6, day: 26), At(6, 30, day: 26), Limit(10), 1));

    Assert.Equal(
      [
        "Locking is on for kid.",
        "kid: allowed until the time for today is used up. 0 of 10 minutes are used today.",
        "kid: locked: the time for today is used up, until 06:00. 10 of 10 minutes are used today.",
        "kid: allowed, and nothing is planned.",
      ], _log.Lines.Select(l => l.Text));
  }

  /// <summary>The time is only counted while somebody sees the desktop.</summary>
  [Fact]
  public void OnlyTimeInUse_Counts_AndTwoSessionsCountOnce()
  {
    _sessions.InUse[1] = Kid.ToLowerInvariant();
    _sessions.InUse[2] = Kid;
    _sessions.InUse[3] = Ivo;
    Run(At(18), At(18, 5), Limit(null));
    Assert.Equal(5, Used());

    _sessions.InUse.Clear();
    _sessions.Locked[1] = Kid;
    _sessions.Background[2] = Kid;
    Run(At(18, 5), At(18, 30), Limit(null));
    Assert.Equal(5, Used());
    // Without an assignment, nobody asks for it.
    Assert.Equal(0, Used(account: Ivo));
  }

  /// <summary>As on the phone: what was used before counts.</summary>
  [Fact]
  public void ALimitThatIsSetLater_CountsWhatWasUsedBefore()
  {
    Assert.Null(Run(At(18), At(18, 20), Limit(null), 1));

    Assert.Equal(At(18, 20), Run(At(18, 20), At(18, 21), Limit(15), 1));
    // The minute in which it was locked does not count.
    Assert.Equal(At(18, 41), Run(At(18, 21), At(19), Limit(40), 1)!.Value, TimeSpan.FromSeconds(20));
    Assert.Null(Run(At(19), At(19, 10), Limit(null), 1));
  }

  [Fact]
  public void ARestart_CostsAMinuteAtMost()
  {
    Run(At(18), At(18, 8), Limit(10), 1);
    var before = Used();

    Restart();

    Assert.InRange(Used(), before - 1.1, before);
    Assert.NotNull(Run(At(18, 8), At(18, 12), Limit(10), 1));
    Restart();
    Assert.Equal(At(18, 12), Run(At(18, 12), At(18, 13), Limit(10), 1));
  }

  [Fact]
  public async Task TheEndOfTheProgram_SavesTheTime()
  {
    Report(Limit(null), At(18));
    _sessions.InUse[1] = Kid;
    using var stop = new CancellationTokenSource();

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _decider.RunAsync(new FakeTime(At(18), At(18, 0).AddSeconds(100), stop), stop.Token));

    Assert.InRange(new DeciderFile(_data.DeciderFile).Find(Kid, Friday).Used.TotalSeconds, 98, 101);
  }

  /// <summary>The settings reach the app, and its report stops the count until somebody is back.</summary>
  [Fact]
  public void WhileNobodyIsThere_TheTimeDoesNotCount()
  {
    Run(At(18), At(18, 5), Limit(10), 1);
    Assert.Equal(5, _programs.Apps[0].Sent[0].PauseAfterMinutes);

    _programs.Apps[0].IsAway = true;
    Assert.Null(Run(At(18, 5), At(18, 40), Limit(10), 1));
    Assert.Equal(5, Used());
    _programs.Apps[0].IsAway = false;

    Assert.Equal(At(18, 45), Run(At(18, 40), At(18, 50), Limit(10), 1)!.Value, TimeSpan.FromSeconds(10));
  }

  /// <summary>Ending the app gains nothing.</summary>
  [Fact]
  public void WhenTheAppEnds_TheTimeCountsAgain()
  {
    Run(At(18), At(18, 1), Limit(null), 1);
    _programs.Apps[0].IsAway = true;
    _programs.Apps[0].HasEnded = true;

    Run(At(18, 1), At(18, 5), Limit(null), 1);

    Assert.Equal(5, Used());
  }

  [Fact]
  public void WithTwoSessions_ItOnlyPausesWhenNobodyIsAtEither()
  {
    Run(At(18), At(18, 1), Limit(null), 1, 2);
    _programs.Apps[0].IsAway = true;
    Run(At(18, 1), At(18, 5), Limit(null), 1, 2);
    Assert.Equal(5, Used());

    _programs.Apps[1].IsAway = true;
    Run(At(18, 5), At(18, 10), Limit(null), 1, 2);
    Assert.Equal(5, Used());
  }

  /// <summary>Nobody knows what happened meanwhile. Setting the clock changes nothing, as another one is used.</summary>
  [Fact]
  public void AfterStandby_TheGapDoesNotCount()
  {
    Run(At(18), At(18, 5), Limit(null), 1);

    _decider.Hold(At(20), TimeSpan.FromHours(2));
    _decider.Hold(At(3), TimeSpan.FromSeconds(1));

    Assert.Equal(5, Used());
  }

  [Fact]
  public void BonusTime_DoesNotCount_AndWhatWasLeftIsStillThere()
  {
    Run(At(18), At(18, 5), Limit(10), 1);
    Assert.Null(Run(At(18, 5), At(18, 20), Limit(10) with { Action = new ParentAction.Bonus(At(18, 5), TimeSpan.FromMinutes(15)) }, 1));
    Assert.Equal(5, Used());

    var state = _programs.Apps[^1].Sent[^1];
    Assert.Equal(LockReason.DailyLimit, state.Reason);
    // A started minute is still left.
    Assert.InRange(state.MinutesLeft!.Value, 5, 6);
    Assert.Equal(At(18, 20), state.BonusEnds);
    Assert.Contains(_log.Lines, l => l.Text.StartsWith("kid: allowed, with bonus time until 18:20, then until the time for today is used up.", StringComparison.Ordinal));
    Assert.Equal(At(18, 25), state.LocksAt!.Value, TimeSpan.FromSeconds(10));
    Assert.Equal(At(18, 25), Run(At(18, 20), At(18, 30), Limit(10) with { Action = new ParentAction.Bonus(At(18, 5), TimeSpan.FromMinutes(15)) }, 1)!.Value, TimeSpan.FromSeconds(10));
  }

  [Fact]
  public void BonusTime_AfterTheLimitWasReached_EndsWithALock()
  {
    var bonus = Limit(10) with { Action = new ParentAction.Bonus(At(18, 12), TimeSpan.FromMinutes(90)) };
    Run(At(18), At(18, 12), Limit(10), 1);

    Assert.Equal(At(19, 42), Run(At(18, 12), At(19, 43), bonus, 1));

    Assert.Contains(_log.Lines, l => l.Text == "kid: allowed, with bonus time until 19:42, then the time for today is used up, until 06:00. 10 of 10 minutes are used today.");
    Assert.Contains(_programs.Apps[^1].Sent, s => s is { MinutesLeft: 0, Reason: LockReason.DailyLimit } && s.BonusEnds == At(19, 42) && s.LocksAt == At(19, 42));
  }

  [Fact]
  public void AnUnlock_LiftsALimitThatWasReached_ForTheRestOfTheDay()
  {
    var unlocked = Limit(10) with { Action = new ParentAction.Unlock(At(18, 15)) };
    Run(At(18), At(18, 15), Limit(10), 1);

    Assert.Null(Run(At(18, 15), At(18, 40), unlocked, 1));
    Restart();
    Assert.Null(Run(At(18, 40), At(18, 45), unlocked, 1));

    Assert.Contains(_log.Lines, l => l.Text == "kid: allowed, and nothing is planned. Daily limit of 10 minutes, which a parent has lifted for today.");
  }

  /// <summary>Whichever comes first.</summary>
  [Fact]
  public void Bedtime_CanComeBeforeTheLimit()
  {
    var rules = Weekly with { DailyLimitChanges = new Dictionary<DateOnly, int?> { [Friday] = 60 } };

    Run(At(21), At(21, 1), rules, 1);

    var state = _programs.Apps[0].Sent[^1];
    Assert.Equal((At(21, 30), LockReason.Bedtime), (state.LocksAt, state.Reason));
    Assert.InRange(state.MinutesLeft!.Value, 59, 60);
    Assert.Equal(At(21, 30), Run(At(21, 1), At(21, 32), rules, 1));
  }

  /// <summary>
  /// The day would seem to begin at midnight without rules, and the used time would be lost.
  /// See <see cref="ScreenTimeRules.LimitResetsAt"/>.
  /// </summary>
  [Fact]
  public void WithoutRules_AtNight_TheUsedTimeIsKept()
  {
    Run(At(23), At(23, 10), Limit(30), 1);
    _used.Save();
    File.Delete(_data.LastRulesFile);
    Restart();

    Run(At(1, day: 26), At(1, 5, day: 26), rules: null, 1);
    Report(Limit(30), At(1, 5, day: 26));
    Run(At(1, 5, day: 26), At(1, 6, day: 26), Limit(30), 1);

    Assert.InRange(Used(), 15.5, 16);
  }

  /// <summary>Summer time begins on 28 March 2027, when 02:00 is followed by 03:00, and nobody uses that hour.</summary>
  [Fact]
  public void TheChangeToSummerTime_GivesAndTakesNothing()
  {
    var start = new DateTimeOffset(2027, 3, 28, 1, 50, 0, TimeSpan.FromHours(1));

    Run(start, start.AddMinutes(20), Limit(null), 1);

    Assert.Equal(20, Used(new(2027, 3, 27)));
  }

  /// <summary>Whatever is wrong with the file, the PC still locks.</summary>
  [Theory]
  [InlineData("damaged")]
  [InlineData("""{ "version": 2, "accounts": [] }""")]
  [InlineData("""{ "version": 1 }""")]
  public void AFileThatCannotBeUsed_IsReported_AndReplaced(string content)
  {
    File.WriteAllText(_data.DeciderFile, content);
    Restart();

    Assert.NotNull(Run(At(18), At(18, 15), Limit(10), 1));

    Assert.EndsWith("The time on this PC is counted from zero again.", Assert.Single(_log.Lines, l => l.Text.StartsWith("The used time in", StringComparison.Ordinal)).Text, StringComparison.Ordinal);
    Assert.Equal(10, new DeciderFile(_data.DeciderFile).Find(Kid, Friday).Used.TotalMinutes, 0.2);
  }

  [Fact]
  public void AFileThatCannotBeWritten_IsReportedOnce_AndDoesNotStopTheLock()
  {
    Directory.CreateDirectory(_data.DeciderFile);

    Assert.NotNull(Run(At(18), At(18, 15), Limit(10), 1));

    Assert.Single(_log.Lines, l => l.Text.StartsWith("The used time cannot be saved", StringComparison.Ordinal));
  }

  [Fact]
  public void SessionsThatCannotBeListed_AreReported_AndNothingIsCounted()
  {
    Run(At(18), At(18, 5), Limit(null), 1);
    _sessions.ListFails = new(5);

    _used.Count(new HashSet<string> { Kid }, TimeSpan.FromSeconds(1), _ => false);
    _used.Count(new HashSet<string> { Kid }, TimeSpan.FromSeconds(1), _ => false);

    Assert.Equal(5, Used());
    Assert.Single(_log.Lines, l => l.Text.StartsWith("The time on this PC cannot be counted: ", StringComparison.Ordinal));
  }
}
