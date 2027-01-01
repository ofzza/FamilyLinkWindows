using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using FamilyLink.Core;
using FamilyLinkWindows.Messages;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

public sealed class SessionAppsTests
{
  private static readonly string Kid = AnasPhone.Account.Id;
  private static readonly ChildState Free = new(true, null, null, null, null);

  private readonly FakeSessions _sessions = new();
  private readonly FakePrograms _programs = new();
  private readonly FakeLog _log = new();
  private readonly SessionApps _apps;
  private ChildState _state = Free;

  public SessionAppsTests() => _apps = new(_sessions, _programs, _log);

  private void Keep(DateTimeOffset now) => _apps.Keep(new Dictionary<string, (string, IAppState)>(StringComparer.OrdinalIgnoreCase) { [Kid] = ("kid", _state) }, now);

  [Fact]
  public void OnlyTheAccountsThatCanBeLocked_GetTheApp_OnceTheyUseThePC()
  {
    _sessions.InUse[1] = IvosPhone.Account.Id;
    Keep(At(18));
    Assert.Empty(_programs.Apps);

    _sessions.InUse[2] = Kid.ToLowerInvariant();
    Keep(At(18, 1));
    Keep(At(18, 2));

    Assert.Equal(2, Assert.Single(_programs.Apps).Session);
  }

  [Fact]
  public void OnlyChanges_AreSent()
  {
    _sessions.InUse[1] = Kid;
    Keep(At(18));
    Keep(At(18, 1));
    _state = Free with { LocksAt = At(21), Reason = LockReason.Bedtime };
    Keep(At(18, 2));

    Assert.Equal([Free, _state], _programs.Apps[0].Sent);
  }

  /// <summary>Windows asks about urgent notifications then, while a parent may still be there.</summary>
  [Fact]
  public void TheFirstNotification_IsShownOnceInAnAccount_AlsoAfterARestart()
  {
    var path = Path.Combine(Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName, "decider.json");
    try
    {
      for (var start = 0; start < 2; start++)
      {
        using var apps = new SessionApps(_sessions, _programs, _log, new(_sessions, new(path), _log));
        _sessions.InUse[1] = Kid;
        apps.Keep(new Dictionary<string, (string, IAppState)>(StringComparer.OrdinalIgnoreCase) { [Kid] = ("kid", _state) }, At(18 + start));
      }
    }
    finally
    {
      Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    Assert.Equal([true, false], _programs.Apps.Select(a => a.IsNew));
  }

  /// <summary>Also in a session that is locked, as the child comes back to it.</summary>
  [Fact]
  public void AnAppThatWasEnded_ComesBack_AndIsToldEverythingAgain()
  {
    _sessions.InUse[1] = Kid;
    Keep(At(18));
    _programs.Apps[0].HasEnded = true;

    Keep(At(19));
    Assert.Single(_programs.Apps);
    Keep(At(19).AddSeconds(2));

    Assert.Equal(2, _programs.Apps.Count);
    Assert.Equal([Free], _programs.Apps[1].Sent);
    Assert.True(_programs.Apps[0].IsDisposed);
    Assert.Empty(_log.Lines);
  }

  [Fact]
  public void AnAppThatKeepsEnding_IsStartedLessOften_AndReportedOnce()
  {
    _sessions.InUse[1] = Kid;
    for (var now = At(18); now < At(18, 10); now = now.AddSeconds(1))
    {
      Keep(now);
      _programs.Apps[^1].HasEnded = true;
    }

    // Five times in the first seconds, and then about once a minute.
    Assert.InRange(_programs.Apps.Count, 13, 16);
    Assert.Equal("The child's app of kid keeps ending, so there may be no warnings.", Assert.Single(_log.Lines).Text);
  }

  [Fact]
  public void AnAppThatCannotBeStarted_IsTriedAgain_AndReportedOnce()
  {
    _sessions.InUse[1] = Kid;
    _programs.Fails = new(5);
    for (var i = 0; i < 10; i++)
    {
      Keep(At(18).AddSeconds(i));
    }
    Assert.Equal(5, _programs.Starts);
    Assert.Contains("cannot be started", Assert.Single(_log.Lines).Text, StringComparison.Ordinal);

    _programs.Fails = null;
    Keep(At(18, 1));
    Assert.Single(_programs.Apps);
  }

  [Fact]
  public void TheAppEnds_WhenTheRulesAreDisabled_WhenTheChildSignsOut_AndWithTheDecider()
  {
    _sessions.InUse[1] = Kid;
    Keep(At(18));
    _apps.Keep(new Dictionary<string, (string, IAppState)>(), At(18, 1));
    Assert.True(_programs.Apps[0].IsDisposed);

    Keep(At(18, 2));
    _sessions.InUse.Clear();
    Keep(At(18, 3));
    Assert.True(_programs.Apps[1].IsDisposed);

    _sessions.InUse[1] = Kid;
    Keep(At(18, 4));
    _apps.Dispose();
    Assert.True(_programs.Apps[2].IsDisposed);
  }

  /// <summary>The child locks the screen for a moment, and comes back.</summary>
  [Fact]
  public void InALockedSession_TheAppStays()
  {
    _sessions.InUse[1] = Kid;
    Keep(At(18));
    _sessions.InUse.Clear();
    _sessions.Locked[1] = Kid;
    Keep(At(18, 1));

    Assert.False(_programs.Apps[0].IsDisposed);
  }

  [Fact]
  public void WhatApplies_IsTranslatedForTheChild()
  {
    var settings = new Settings { TimeZone = Zagreb.Id, UseFamilyLink = true, Assignments = [AnasPhone], GracePeriod = new() { NeedsParentHours = 2 } };
    ChildState Decide(KnownRules known, DateTimeOffset now) => new Decisions(settings, Zagreb, now, canLock: true).Decide(AnasPhone, known, null, now).State;

    Assert.Equal(new(true, At(21, 30), LockReason.Bedtime, null, null), Decide(new(Weekly, At(18)), At(18)));
    Assert.Equal(new(false, null, LockReason.Bedtime, null, null), Decide(new(Weekly, At(22)), At(22)));
    Assert.Equal(new(false, null, LockReason.Parent, null, null), Decide(new(new() { Action = new ParentAction.Lock(At(12)) }, At(18)), At(18)));
    Assert.Equal(new(true, At(20), LockReason.RulesTooOld, At(18), At(20)), Decide(new KnownRules(Weekly, At(18)).Failed(At(18), needsParent: true), At(19)));
    // The end of bonus time only matters when something follows, and here bedtime does.
    var bonus = new ParentAction.Bonus(At(21), TimeSpan.FromHours(2));
    Assert.Equal(At(23), Decide(new(Weekly with { Action = bonus }, At(21, 45)), At(21, 45)).LocksAt);
    Assert.Equal(Free, new Decisions(settings, Zagreb, At(18), canLock: true).Decide(AnasPhone, null, null, At(18)).State);
    // Whatever the decider runs in, the child sees the hours of the rules.
    Assert.Equal(TimeSpan.FromHours(1), Decide(new(Weekly, At(18)), At(18).ToUniversalTime()).LocksAt!.Value.Offset);
  }

  [Theory]
  [InlineData("10.0.1", true)]
  [InlineData("9.0.1", false)]
  [InlineData(null, false)]
  public void TheDesktopRuntime_IsFoundNextToTheOtherOne(string? version, bool expected)
  {
    var shared = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;
    try
    {
      var runtime = Directory.CreateDirectory(Path.Combine(shared, "Microsoft.NETCore.App", "10.0.1")).FullName;
      if (version is not null)
      {
        Directory.CreateDirectory(Path.Combine(shared, "Microsoft.WindowsDesktop.App", version));
      }

      Assert.Equal(expected, AppSetup.HasDesktopRuntime(runtime + Path.DirectorySeparatorChar));
    }
    finally
    {
      Directory.Delete(shared, recursive: true);
    }
  }

  /// <summary>The real connection. This user stands in for both the decider and the child.</summary>
  [Fact]
  [SupportedOSPlatform("windows")]
  public async Task TheLatestState_ArrivesThroughThePipe_AndDisposingEndsIt()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");
    using var me = WindowsIdentity.GetCurrent();
    using var pipe = new AppPipe(me.User!.Value, AppKind.Child);
    // Nobody reads yet, so only the last one is worth sending.
    pipe.Send(Free);
    pipe.Send(Free with { LocksAt = At(21) });

    await using var client = new NamedPipeClientStream(".", pipe.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
    await client.ConnectAsync(5000, TestContext.Current.CancellationToken);
    using var reader = new StreamReader(client);
    var first = ChildState.Parse((await reader.ReadLineAsync(TestContext.Current.CancellationToken))!);
    pipe.Send(Free with { LocksAt = At(22) });
    var second = ChildState.Parse((await reader.ReadLineAsync(TestContext.Current.CancellationToken))!);
    pipe.Dispose();

    Assert.Equal((At(21), At(22)), (first.LocksAt, second.LocksAt));
    Assert.Null(await reader.ReadLineAsync(TestContext.Current.CancellationToken));
  }

  /// <summary>With exactly the rights that a child has, and as the app connects.</summary>
  [Fact]
  [SupportedOSPlatform("windows")]
  public async Task WhatTheAppReports_Arrives_AndEverythingElseIsIgnored()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");
    using var pipe = new AppPipe(Kid, AppKind.Child);
    await using var client = new NamedPipeClientStream(".", pipe.Name, AppPipe.ChildRights, PipeOptions.Asynchronous, TokenImpersonationLevel.None, HandleInheritability.None);
    await client.ConnectAsync(5000, TestContext.Current.CancellationToken);
    async Task WaitFor(bool isAway)
    {
      for (var i = 0; i < 100 && pipe.Report.IsAway != isAway; i++)
      {
        await Task.Delay(50, TestContext.Current.CancellationToken);
      }
      Assert.Equal(isAway, pipe.Report.IsAway);
    }

    Assert.False(pipe.Report.IsAway);
    await client.WriteAsync(new[] { Presence.Away }, TestContext.Current.CancellationToken);
    await WaitFor(true);
    // More than fits at once, without any meaning before the last character.
    await client.WriteAsync(new byte[1000].Append(Presence.Here).ToArray(), TestContext.Current.CancellationToken);
    for (var i = 0; i < 300 && pipe.Report.IsAway; i++)
    {
      await Task.Delay(50, TestContext.Current.CancellationToken);
    }
    Assert.False(pipe.Report.IsAway);
    // It still works in the other direction.
    pipe.Send(Free);
    using var reader = new StreamReader(client);
    Assert.Equal(Free, ChildState.Parse((await reader.ReadLineAsync(TestContext.Current.CancellationToken))!));
  }

  /// <summary>A child can end the app, or send anything.</summary>
  [Fact]
  public void AReport_IsOnlyBelievedForAShortTime()
  {
    using var stop = new CancellationTokenSource();
    var time = new FakeTime(At(18), At(19), stop);
    var report = new AwayReport(time);
    void Wait(int seconds) => time.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(seconds), Timeout.InfiniteTimeSpan);

    Assert.False(report.IsAway);
    report.Receive("?a?"u8);
    Assert.True(report.IsAway);
    Wait(15);
    Assert.True(report.IsAway);
    report.Receive("nothing with a meaning: 1234"u8[24..]);
    Wait(1);
    Assert.False(report.IsAway);
    report.Receive("ha"u8);
    Assert.True(report.IsAway);
    report.Receive("ah"u8);
    Assert.False(report.IsAway);
  }

  [Fact]
  public void WithoutTheApp_SomebodyIsThere()
  {
    _sessions.InUse[1] = Kid;
    Assert.False(_apps.IsAway(1));
    Keep(At(18));
    Assert.False(_apps.IsAway(1));
    _programs.Apps[0].IsAway = true;
    Assert.True(_apps.IsAway(1));
    Assert.False(_apps.IsAway(2));

    _programs.Apps[0].HasEnded = true;
    Assert.False(_apps.IsAway(1));
    // The next one starts from the beginning.
    Keep(At(18, 1));
    Keep(At(18, 2));
    Assert.Equal(2, _programs.Apps.Count);
    Assert.False(_apps.IsAway(1));
  }

  private static readonly ParentState Nothing = new([], null, null);

  private void Keep(DateTimeOffset now, params (string Id, string Name, IAppState State)[] accounts) =>
    _apps.Keep(accounts.ToDictionary(a => a.Id, a => (a.Name, a.State), StringComparer.OrdinalIgnoreCase), now);

  [Fact]
  public void AParent_GetsTheOtherApp_WithoutTheFirstNotificationOfTheChild()
  {
    var parent = IvosPhone.Account.Id;
    (_sessions.InUse[1], _sessions.InUse[2]) = (Kid, parent);
    Keep(At(18), (Kid, "kid", Free), (parent, "parent", Nothing));
    Keep(At(18, 1), (Kid, "kid", Free), (parent, "parent", new ParentState([], At(18), null)));
    // The same again is not worth sending.
    Keep(At(18, 2), (Kid, "kid", Free), (parent, "parent", new ParentState([], At(18), null)));

    Assert.Equal([AppKind.Child, AppKind.Parent], _programs.Apps.Select(a => a.Kind));
    Assert.Equal([Nothing, new([], At(18), null)], _programs.Apps[1].SentToParent);
    Assert.False(_programs.Apps[1].IsNew);
    Assert.Single(_programs.Apps[0].Sent);
  }

  /// <summary>Otherwise, a child would go on seeing what is meant for a parent.</summary>
  [Fact]
  public void AnAccountThatBecomesOneOfAChild_LosesTheParentsApp()
  {
    _sessions.InUse[1] = Kid;
    Keep(At(18), (Kid, "kid", Nothing));
    Keep(At(18, 1), (Kid, "kid", Free));

    Assert.True(_programs.Apps[0].IsDisposed);
    Assert.Equal(AppKind.Child, _programs.Apps[1].Kind);
    Assert.False(_programs.Apps[1].IsDisposed);
  }

  /// <summary>A problem with one app must not keep a child from getting warnings.</summary>
  [Fact]
  public void WhenOneAppCannotBeStarted_TheOthersStillAre_AndEachProblemIsReportedOnce()
  {
    var parent = IvosPhone.Account.Id;
    (_sessions.InUse[1], _sessions.InUse[2]) = (parent, Kid);
    _programs.Fails = new(5);
    _programs.FailsOnlyFor = AppKind.Parent;
    for (var i = 0; i < 10; i++)
    {
      Keep(At(18).AddSeconds(i), (Kid, "kid", Free), (parent, "parent", Nothing));
    }

    Assert.Equal(AppKind.Child, Assert.Single(_programs.Apps).Kind);
    Assert.StartsWith("The parent's app of parent cannot be started", Assert.Single(_log.Lines).Text, StringComparison.Ordinal);
  }

  /// <summary>Windows does not replace the folder of a program that still runs, and the update would fail.</summary>
  [Fact]
  public void WithTheDecider_TheWindowForChangesEndsToo()
  {
    _apps.Dispose();

    Assert.Equal(1, _programs.ParentAppsEnded);
  }

  /// <summary>What a parent can change needs the approval of Windows, so nothing may get in this way.</summary>
  [Fact]
  [SupportedOSPlatform("windows")]
  public async Task AParentsApp_CanOnlyRead()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");
    using var pipe = new AppPipe(Kid, AppKind.Parent);
    pipe.Send(Nothing);
    await using var client = new NamedPipeClientStream(".", pipe.Name, AppPipe.ParentRights, PipeOptions.Asynchronous, TokenImpersonationLevel.None, HandleInheritability.None);
    await client.ConnectAsync(5000, TestContext.Current.CancellationToken);
    using var reader = new StreamReader(client);

    Assert.Equal(Nothing, ParentState.Parse((await reader.ReadLineAsync(TestContext.Current.CancellationToken))!));
    Assert.False(client.CanWrite);
    var rule = Assert.Single(AppPipe.Protect(Kid, AppKind.Parent).GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>(), r => r.IdentityReference.Value == Kid);
    Assert.False(rule.PipeAccessRights.HasFlag(PipeAccessRights.WriteData));
    Assert.False(rule.PipeAccessRights.HasFlag(PipeAccessRights.CreateNewInstance));
  }

  /// <summary>Everybody else on the PC is kept out, and the child cannot open another one of the same name.</summary>
  [Fact]
  [SupportedOSPlatform("windows")]
  public void ThePipe_IsOnlyForTheDeciderAndTheChild()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");
    using var me = WindowsIdentity.GetCurrent();

    var rules = AppPipe.Protect(Kid, AppKind.Child).GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>()
      .Where(r => r.AccessControlType == AccessControlType.Allow).ToDictionary(r => r.IdentityReference.Value, r => r.PipeAccessRights);

    Assert.Equal(new[] { Kid, me.User!.Value }.Order(StringComparer.Ordinal), rules.Keys.Order(StringComparer.Ordinal));
    Assert.Equal(AppPipe.ChildRights, rules[Kid]);
    Assert.False(AppPipe.ChildRights.HasFlag(PipeAccessRights.CreateNewInstance));
  }

  /// <summary>Creates the windows, the icon and a notification of the real apps, and shows none of them.</summary>
  [Theory]
  [InlineData(ChildAppNames.Folder, ChildAppNames.FileName)]
  [InlineData(ParentAppNames.Folder, ParentAppNames.FileName)]
  public async Task TheRealApps_CanCreateEverything(string folder, string file)
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");

    using var app = Process.Start(Path.Combine(AppContext.BaseDirectory, folder, file), "--check");
    await app.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

    Assert.Equal(0, app.ExitCode);
  }
}

/// <summary>Stands in for the programs in the sessions of others.</summary>
internal sealed class FakePrograms : ISessionPrograms
{
  internal sealed class App(int session, AppKind kind, bool isNew) : ISessionApp
  {
    public AppKind Kind => kind;
    public bool IsNew => isNew;
    public int Session => session;
    public List<ChildState> Sent { get; } = [];
    public List<ParentState> SentToParent { get; } = [];
    public bool HasEnded { get; set; }
    public bool IsDisposed { get; private set; }
    public bool IsAway { get; set; }
    public void Send(IAppState state)
    {
      if (state is ParentState parent)
      {
        SentToParent.Add(parent);
      }
      else
      {
        Sent.Add((ChildState)state);
      }
    }

    public void Dispose() => IsDisposed = true;
  }

  public List<App> Apps { get; } = [];
  public int Starts { get; private set; }
  public Win32Exception? Fails { get; set; }

  /// <summary>Only this one fails, or both when <see langword="null"/>.</summary>
  public AppKind? FailsOnlyFor { get; set; }

  /// <summary>Which sessions were muted, and whether that works.</summary>
  public List<int> Muted { get; } = [];
  public bool CanMute { get; set; } = true;
  public Action OnMute { get; set; } = () => { };

  /// <summary>How often the windows of parents were ended.</summary>
  public int ParentAppsEnded { get; private set; }
  public void EndParentApps() => ParentAppsEnded++;

  public ISessionApp Start(int session, string account, AppKind kind, bool isNew)
  {
    Starts++;
    if (Fails is not null && (FailsOnlyFor ?? kind) == kind)
    {
      throw Fails;
    }
    Apps.Add(new(session, kind, isNew));
    return Apps[^1];
  }

  public bool Mute(int session, string account, TimeSpan longest)
  {
    Muted.Add(session);
    OnMute();
    return Fails is null ? CanMute : throw Fails;
  }
}
