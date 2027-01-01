using System.Diagnostics;
using System.Runtime.Versioning;
using FamilyLink.Core;
using FamilyLinkWindows.Messages;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

public sealed class LockingTests : IDisposable
{
  private static readonly string Kid = AnasPhone.Account.Id;
  private static readonly string Ivo = IvosPhone.Account.Id;
  private const string Parent = "S-1-5-21-1-1-1-1000";
  private static readonly Dictionary<string, string> OnlyKid = new(StringComparer.OrdinalIgnoreCase) { [Kid] = "kid" };

  private readonly string _directory = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;
  private readonly FakeSessions _sessions = new();
  private readonly FakeLog _log = new();
  private readonly SessionLock _lock;
  private readonly DataDirectory _data;

  public LockingTests()
  {
    _lock = new(_sessions, _log);
    _data = DataDirectory.OfReader(_directory, _directory);
  }

  public void Dispose()
  {
    _data.Dispose();
    Directory.Delete(_directory, recursive: true);
  }

  [Fact]
  public void OnlyTheLockedAccount_IsDisconnected_InEverySession()
  {
    _sessions.InUse[1] = Parent;
    _sessions.InUse[2] = Kid.ToLowerInvariant();
    _sessions.InUse[3] = Kid;
    // The sign-in screen.
    _sessions.InUse[4] = null;

    _lock.Hold(OnlyKid, At(18));

    Assert.Equal([2, 3], _sessions.Disconnected);
    Assert.Empty(_log.Lines);
  }

  [Fact]
  public void AnEarlySignIn_IsLockedAgainAtOnce_AndNotLogged()
  {
    for (var i = 0; i < 20; i++)
    {
      _sessions.InUse[1] = Kid;
      _lock.Hold(OnlyKid, At(18).AddMilliseconds(500 * i));
      _lock.Hold(OnlyKid, At(18).AddMilliseconds(500 * i + 250));
    }

    Assert.Equal(20, _sessions.Disconnected.Count);
    Assert.Empty(_log.Lines);
  }

  [Fact]
  public void NobodyToLock_TouchesNothing()
  {
    _sessions.InUse[1] = Kid;
    _sessions.ListFails = new(5);

    _lock.Hold(new Dictionary<string, string>(), At(18));

    Assert.Empty(_sessions.Disconnected);
    Assert.Empty(_log.Lines);
  }

  [Fact]
  public void AFailure_IsRepeatedEverySecond_ReportedOnce_AndDoesNotStopTheOthers()
  {
    _sessions.InUse[1] = Kid;
    _sessions.InUse[2] = Ivo;
    _sessions.Fails[1] = new(5);
    var both = new Dictionary<string, string>(OnlyKid) { [Ivo] = "ivo" };

    for (var i = 0; i < 12; i++)
    {
      _lock.Hold(both, At(18).AddMilliseconds(250 * i));
    }

    Assert.Equal(3, _sessions.Disconnected.Count(id => id == 1));
    Assert.Single(_sessions.Disconnected, 2);
    Assert.StartsWith("kid cannot be locked: ", Assert.Single(_log.Lines).Text, StringComparison.Ordinal);
  }

  /// <summary>Otherwise setting the clock back would give time until it has caught up.</summary>
  [Fact]
  public void AClockThatIsSetBack_DoesNotDelayTheNextAttempt()
  {
    _sessions.InUse[1] = Kid;
    _sessions.HasNoEffect = true;

    _lock.Hold(OnlyKid, At(18));
    _lock.Hold(OnlyKid, At(17));

    Assert.Equal(2, _sessions.Disconnected.Count);
  }

  [Fact]
  public void AttemptsWithoutAnEffect_AreReportedOnce()
  {
    _sessions.InUse[1] = Kid;
    _sessions.HasNoEffect = true;

    for (var i = 0; i < 30; i++)
    {
      _lock.Hold(OnlyKid, At(18).AddSeconds(i));
    }

    Assert.Equal("kid is still not locked after 5 attempts.", Assert.Single(_log.Lines).Text);
  }

  /// <summary>Muting fails once the desktop is gone.</summary>
  [Fact]
  public void TheSound_IsMutedBeforeTheLock_AndOnlyOnce()
  {
    var programs = new FakePrograms { OnMute = () => Assert.Empty(_sessions.Disconnected) };
    var locks = new SessionLock(_sessions, _log, programs);
    for (var i = 0; i < 3; i++)
    {
      _sessions.InUse[1] = Kid;
      _sessions.InUse[2] = Parent;
      locks.Hold(OnlyKid, At(18, i));
      programs.OnMute = () => { };
    }
    Assert.Equal([1], programs.Muted);
    Assert.Equal([1, 1, 1], _sessions.Disconnected);

    // The next lock mutes again.
    locks.Hold(new Dictionary<string, string>(), At(19));
    _sessions.InUse[1] = Kid;
    locks.Hold(OnlyKid, At(20));
    Assert.Equal([1, 1], programs.Muted);
  }

  /// <summary>Starting a program takes a moment, in which the desktop would be shown.</summary>
  [Fact]
  public void AnEarlySignIn_IsNotMuted_AlsoInANewSession()
  {
    var programs = new FakePrograms();
    var locks = new SessionLock(_sessions, _log, programs);
    locks.Hold(OnlyKid, At(18));

    _sessions.InUse[5] = Kid;
    locks.Hold(OnlyKid, At(18, 1));

    Assert.Empty(programs.Muted);
    Assert.Equal([5], _sessions.Disconnected);
  }

  /// <summary>Music plays on after Win+L. In a session that is not shown, muting would hit whoever uses the PC instead.</summary>
  [Fact]
  public void BehindTheLockScreen_TheSoundIsMutedToo_ButNotInTheBackground()
  {
    var programs = new FakePrograms();
    var locks = new SessionLock(_sessions, _log, programs);
    _sessions.Locked[1] = Kid;
    _sessions.Background[2] = Kid;

    locks.Hold(OnlyKid, At(18));
    locks.Hold(OnlyKid, At(18, 1));

    Assert.Equal([1], programs.Muted);
    Assert.Empty(_sessions.Disconnected);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void WhenMutingFails_ItLocksAnyway_AndReportsItOnce(bool throws)
  {
    var locks = new SessionLock(_sessions, _log, new FakePrograms { CanMute = false, Fails = throws ? new(5) : null });
    for (var i = 0; i < 3; i++)
    {
      _sessions.InUse[1] = Kid;
      locks.Hold(OnlyKid, At(18, i));
      locks.Hold(new Dictionary<string, string>(), At(18, i).AddSeconds(30));
    }

    Assert.Equal(3, _sessions.Disconnected.Count);
    Assert.StartsWith("The sound could not be muted for kid: ", Assert.Single(_log.Lines).Text, StringComparison.Ordinal);
  }

  /// <summary>The app is only for accounts that can be locked, and a lock comes first.</summary>
  [Fact]
  public void TheDecider_KeepsTheAppRunning_AndTellsItWhatApplies()
  {
    var programs = new FakePrograms();
    using var apps = new SessionApps(_sessions, programs, _log);
    var decider = new DeciderLoop(_data, _log, At(18), _lock, apps);
    Locking.Save(_data.SettingsFile);
    Report(At(18), Weekly);

    Step(decider, At(18));
    Step(decider, At(18, 1));
    var app = Assert.Single(programs.Apps);
    Assert.Equal(1, app.Session);
    Assert.Equal([At(21, 30)], app.Sent.Select(s => s.LocksAt!.Value));

    // A change of the settings reaches a running app.
    (Locking with { Timing = new() { WarnMinutesBefore = [20], AskForParentEveryMinutes = 45 } }).Save(_data.SettingsFile);
    Step(decider, At(18, 2));
    Step(decider, At(18, 3));
    Assert.Equal([WarningTimes.Default, new([20], 30, 45)], app.Sent.Select(s => s.Times));

    programs.Fails = new(5);
    app.HasEnded = true;
    Report(At(22), Weekly);
    Assert.Equal([1], Step(decider, At(22)));
  }

  /// <summary>Also about accounts whose rules are disabled, which get no app themselves.</summary>
  [Fact]
  public void TheDecider_TellsTheParentsAboutEveryAccount()
  {
    var programs = new FakePrograms();
    using var apps = new SessionApps(_sessions, programs, _log);
    var decider = new DeciderLoop(_data, _log, At(18), _lock, apps);
    _sessions.InUse[3] = Parent;
    Locking.SetParent(new(Parent, "parent"), true).Save(_data.SettingsFile);
    Report(At(18), Weekly);
    Step(decider, At(18));

    var app = Assert.Single(programs.Apps, a => a.Kind == AppKind.Parent);
    Assert.Equal(3, app.Session);
    var state = Assert.Single(app.SentToParent);
    Assert.Equal([("kid", true, At(21, 30)), ("ivo", false, At(21, 30))], state.Accounts.Select(a => (a.Name, a.IsEnabled, a.State.LocksAt!.Value)));
    Assert.Null(state.Problem);

    Report(At(18, 5), Weekly, failingSince: At(18, 5));
    Step(decider, At(18, 5));
    Assert.True(app.SentToParent[^1].Problem!.NeedsParent);

    // The last account of a child can be removed, and the parent stays one.
    new Settings { Parents = [new(Parent, "parent")] }.Save(_data.SettingsFile);
    Step(decider, At(18, 6));
    Assert.Empty(app.SentToParent[^1].Accounts);
    Assert.False(app.IsDisposed);
  }

  [Fact]
  public void WhenTheSessionsCannotBeListed_ItIsReportedOnce_AndTriedAgain()
  {
    _sessions.InUse[1] = Kid;
    _sessions.ListFails = new(5);
    _lock.Hold(OnlyKid, At(18));
    _lock.Hold(OnlyKid, At(18, 1));
    Assert.Contains("cannot be listed", Assert.Single(_log.Lines).Text, StringComparison.Ordinal);

    _sessions.ListFails = null;
    _lock.Hold(OnlyKid, At(18, 2));
    Assert.Equal([1], _sessions.Disconnected);
  }

  private static readonly Settings Locking = new() { TimeZone = Zagreb.Id, UseFamilyLink = true, Assignments = [AnasPhone with { Enabled = true }, IvosPhone] };

  /// <summary>Leaves what the reader would.</summary>
  private void Report(DateTimeOffset at, ScreenTimeRules rules, DateTimeOffset? failingSince = null) => new LastRules(_data.LastRulesFile).Save(
    new[] { AnasPhone, IvosPhone }.ToDictionary(a => a, _ => failingSince is { } since ? new KnownRules(rules, since).Failed(since, needsParent: true) : new KnownRules(rules, at)),
    new(at, null, failingSince is null ? new Dictionary<Assignment, ReadFailure>()
      : new[] { AnasPhone, IvosPhone }.ToDictionary(a => a, _ => new ReadFailure(null, "It does not work."))));

  private static readonly ScreenTimeRules Lock = new() { Action = new ParentAction.Lock(At(12)) };

  /// <summary>Both use the PC. Returns who is disconnected.</summary>
  private int[] Step(DeciderLoop decider, DateTimeOffset now)
  {
    _sessions.InUse[1] = Kid;
    _sessions.InUse[2] = Ivo;
    _sessions.Disconnected.Clear();
    decider.Look(now);
    decider.Hold(now);
    return [.. _sessions.Disconnected];
  }

  /// <summary>Both accounts have the same rules, but only one is locked.</summary>
  [Fact]
  public void OnlyWhereTheRulesAreEnabled_ItLocks_UntilTheRulesAllowItAgain()
  {
    var decider = new DeciderLoop(_data, _log, At(18), _lock);
    Locking.Save(_data.SettingsFile);

    Report(At(18), new());
    Assert.Empty(Step(decider, At(18)));
    Report(At(18, 5), Lock);
    Assert.Equal([1], Step(decider, At(18, 5)));
    Assert.Equal([1], Step(decider, At(18, 6)));
    Report(At(18, 10), new());
    Assert.Empty(Step(decider, At(18, 10)));

    Assert.Equal(
      [
        "The screen time rules are enabled for kid.",
        "kid: allowed, and nothing is planned.", "ivo: allowed, and nothing is planned.",
        "kid: locked by a parent, until a parent unlocks it.", "ivo: would lock: locked by a parent, until a parent unlocks it.",
        "kid: allowed, and nothing is planned.", "ivo: allowed, and nothing is planned.",
      ], _log.Lines.Select(l => l.Text));
  }

  [Fact]
  public void RulesThatAreEnabledOrDisabledWhileItRuns_AppliesAtTheNextLook()
  {
    var decider = new DeciderLoop(_data, _log, At(22), _lock);
    Report(At(22), Weekly);

    (Locking with { Assignments = [AnasPhone] }).Save(_data.SettingsFile);
    Assert.Empty(Step(decider, At(22)));
    Locking.Save(_data.SettingsFile);
    Assert.Equal([1], Step(decider, At(22, 1)));
    (Locking with { Assignments = [AnasPhone] }).Save(_data.SettingsFile);
    Assert.Empty(Step(decider, At(22, 2)));
    Locking.Save(_data.SettingsFile);
    Step(decider, At(22, 3));
    // Removed from the settings.
    (Locking with { Assignments = [IvosPhone] }).Save(_data.SettingsFile);
    Assert.Empty(Step(decider, At(22, 4)));

    Assert.Contains(_log.Lines, l => l.Text == "kid: locked: bedtime until 07:00.");
  }

  /// <summary>Only the installed program locks, whatever the settings say.</summary>
  [Fact]
  public void ByHand_NothingIsLocked()
  {
    Locking.Save(_data.SettingsFile);
    Report(At(18), Lock);

    Assert.Empty(Step(new(_data, _log, At(18)), At(18)));

    Assert.Contains(_log.Lines, l => l.Text.StartsWith("kid: would lock: ", StringComparison.Ordinal));
    Assert.DoesNotContain(_log.Lines, l => l.Text.StartsWith("The screen time rules", StringComparison.Ordinal));
  }

  /// <summary>A mistake in the file must neither lock nor unlock.</summary>
  [Fact]
  public void SettingsThatCannotBeUsed_ChangeNothing()
  {
    var decider = new DeciderLoop(_data, _log, At(18), _lock);
    Locking.Save(_data.SettingsFile);
    Report(At(18), Lock);
    Step(decider, At(18));

    File.WriteAllText(_data.SettingsFile, "damaged");

    Assert.Equal([1], Step(decider, At(18, 1)));
  }

  [Fact]
  public void AfterTheGracePeriod_MoreTimeUnlocks_ButNotDuringBedtime()
  {
    var decider = new DeciderLoop(_data, _log, At(12), _lock);
    var settings = Locking with { GracePeriod = new() { NeedsParentHours = 1 } };
    settings.Save(_data.SettingsFile);
    Report(At(18), Weekly, failingSince: At(16));
    Assert.Equal([1], Step(decider, At(18)));

    (settings with { GracePeriod = settings.GracePeriod with { ExtendedUntil = At(18, 15) } }).Save(_data.SettingsFile);
    Assert.Empty(Step(decider, At(18, 1)));
    Assert.Equal([1], Step(decider, At(18, 15)));

    (settings with { GracePeriod = settings.GracePeriod with { ExtendedUntil = At(23) } }).Save(_data.SettingsFile);
    Report(At(22), Weekly, failingSince: At(16));
    Assert.Equal([1], Step(decider, At(22)));
    Assert.Contains(_log.Lines, l => l.Text == "kid: allowed until 18:15, then locked until the rules can be read again. It does not work. The last known rules are from 16:00. They apply until 18:15, then it locks.");
  }

  /// <summary>In the time between two decisions, early sign-ins are still noticed.</summary>
  [Theory]
  [InlineData(250, 5, 20)]
  [InlineData(1000, 5, 5)]
  [InlineData(5000, 1, 1)]
  public async Task WhileLocked_TheSessionsAreCheckedAsOftenAsTheSettingsSay(int check, int decide, int expected)
  {
    (Locking with { Timing = new() { CheckSessionsEveryMilliseconds = check, DecideEverySeconds = decide } }).Save(_data.SettingsFile);
    Report(At(18), Lock);
    var counting = new CountingSessions();
    using var stop = new CancellationTokenSource();

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
      new DeciderLoop(_data, _log, At(18), new(counting, _log)).RunAsync(new FakeTime(At(18), At(18).AddSeconds(decide), stop), stop.Token));

    Assert.InRange(counting.Lists, expected, expected + 1);
  }

  private sealed class CountingSessions : IWindowsSessions
  {
    public int Lists { get; private set; }

    public IReadOnlyList<WindowsSession> List()
    {
      Lists++;
      return [];
    }

    public string? FindAccount(int session) => null;
    public void Disconnect(int session) => throw new InvalidOperationException();
  }

  /// <summary>Only looks. Whoever runs this must not be disconnected.</summary>
  [Fact]
  [SupportedOSPlatform("windows")]
  public void TheSessionsOfThisPC_AreListed()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");
    using var me = Process.GetCurrentProcess();

    var sessions = new WindowsSessions().List();

    Assert.Contains(sessions, s => s.Id == me.SessionId);
    // Windows' own session, which never has a desktop.
    Assert.False(sessions.Single(s => s.Id == 0).IsInUse);
  }

  /// <summary>Against a lock that is older, until a parent makes a new one, which the reader brings.</summary>
  [Fact]
  public void ExtraTime_UnlocksWithinOneLook_AndANewerLockEndsIt()
  {
    var decider = new DeciderLoop(_data, _log, At(18), _lock);
    Locking.Save(_data.SettingsFile);
    Report(At(18), Lock);
    Assert.Equal([1], Step(decider, At(18)));

    (Locking with { Assignments = [Locking.Assignments[0] with { ExtraTime = new(At(18), At(20)) }, IvosPhone] }).Save(_data.SettingsFile);
    Assert.Empty(Step(decider, At(18, 1)));
    Report(At(18, 5), new() { Action = new ParentAction.Lock(At(18, 4)) });
    Assert.Equal([1], Step(decider, At(18, 5)));
    // Unlocking it brings back what is left.
    Report(At(18, 10), new() { Action = new ParentAction.Unlock(At(18, 9)) });
    Assert.Empty(Step(decider, At(18, 10)));
    Assert.EndsWith("Extra time until 20:00.", _log.Lines[^2].Text, StringComparison.Ordinal);
  }

  /// <summary>That is when the grace period ends, so when it is needed most.</summary>
  [Fact]
  public void ExtraTime_WorksWithABrokenReader()
  {
    var decider = new DeciderLoop(_data, _log, At(18), _lock);
    Locking.Save(_data.SettingsFile);
    Report(At(18), new(), failingSince: At(17, day: 24));
    Assert.Equal([1], Step(decider, At(18)));

    (Locking with { Assignments = [Locking.Assignments[0] with { ExtraTime = new(At(18), At(20)) }] }).Save(_data.SettingsFile);
    Assert.Empty(Step(decider, At(19, 59)));
    Assert.Equal([1], Step(decider, At(20)));
  }
}
