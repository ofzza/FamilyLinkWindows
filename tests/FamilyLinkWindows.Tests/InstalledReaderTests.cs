using FamilyLink.Core;
using FamilyLink.Reader;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>How <c>--setup</c> works with the installed reader.</summary>
public sealed class InstalledReaderTests : IDisposable
{
  private readonly string _root = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;
  private readonly FakeWindows _windows = new() { User = new("S-1-5-21-1-1-1-1005", IsOurs: true, IsAdministrator: false), IsRunning = true };
  private readonly CancellationTokenSource _stop = new();
  private readonly DataDirectory _data;
  private readonly InstalledReader _reader;
  private DateTimeOffset _lastRead = At(17, 50);

  public InstalledReaderTests()
  {
    var working = Directory.CreateDirectory(Path.Combine(_root, "main")).FullName;
    var shared = Directory.CreateDirectory(Path.Combine(_root, "shared")).FullName;
    _data = DataDirectory.OfReader(working, shared);
    _reader = new(_data, _windows, _windows, new FakeTime(At(18), At(20), _stop));
  }

  public void Dispose()
  {
    _data.Dispose();
    _stop.Dispose();
    Directory.Delete(_root, recursive: true);
  }

  /// <summary>Leaves what the reader would after a read.</summary>
  private void Report(ReadFailure? general = null, ReadFailure? ofAna = null, bool family = true, ScreenTimeRules? rules = null)
  {
    _lastRead = _lastRead.AddMinutes(1);
    if (family)
    {
      new FamilyFile(_data.FamilyFile).Save([FakeReader.Ana, FakeReader.Ivo]);
    }
    new LastRules(_data.LastRulesFile).Save(
      new Dictionary<Assignment, KnownRules> { [AnasPhone] = new(rules ?? new(), _lastRead) },
      new(_lastRead, general, ofAna is null ? new Dictionary<Assignment, ReadFailure>() : new() { [AnasPhone] = ofAna }));
  }

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  private Task<IReadOnlyDictionary<string, ScreenTimeRules>> ReadRules() => _reader.ReadRulesAsync("child-ana", At(18), Zagreb, Token);

  [Fact]
  public async Task TheFamily_ComesFromTheReader()
  {
    Report();

    Assert.Equal(["Ana", "Ivo"], (await _reader.ListChildrenAsync(Token)).Select(c => c.Name));
    Assert.Empty(_windows.Steps);
  }

  [Fact]
  public async Task AnExpiredSignIn_IsPassedOn_AlthoughTheFamilyIsKnown()
  {
    Report(ofAna: new(ReadProblem.SignedOut, "The Google sign-in has expired."));

    Assert.Equal(ReadProblem.SignedOut, (await Assert.ThrowsAsync<FamilyLinkException>(() => _reader.ListChildrenAsync(Token))).Problem);
  }

  [Fact]
  public async Task WithoutAConnection_TheFamilyIsStillKnown()
  {
    Report(general: new(ReadProblem.Unreachable, "There is no connection."));
    Assert.Equal(2, (await _reader.ListChildrenAsync(Token)).Count);

    File.Delete(_data.FamilyFile);
    Assert.Equal(ReadProblem.Unreachable, (await Assert.ThrowsAsync<FamilyLinkException>(() => _reader.ListChildrenAsync(Token))).Problem);
  }

  /// <summary>The read before the change must not look like the result of the change.</summary>
  [Fact]
  public async Task AfterAChange_ItWaitsForTheNextRead()
  {
    Report();
    _windows.OnStart = () => Report(rules: new() { Action = new ParentAction.Lock(At(12)) });

    _reader.Save(new() { TimeZone = Zagreb.Id, Assignments = [AnasPhone] });

    Assert.Equal(["stop", "start"], _windows.Steps);
    Assert.Single(Settings.Load(_data.SettingsFile).Assignments);
    Assert.IsType<ParentAction.Lock>((await ReadRules())["ana-phone"].Action);
    Assert.Equal("The last read at 2026-12-25 17:52 worked.", _reader.Status(Zagreb));
  }

  [Fact]
  public void TheUsedTime_IsShown_AsTheDeciderHasSavedIt()
  {
    var settings = new Settings { TimeZone = Zagreb.Id, Assignments = [AnasPhone with { Enabled = true }] };
    Report(rules: new() { DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 120 } });
    Assert.Equal("Now for kid: allowed until the time for today is used up. 0 of 120 minutes are used today.", _reader.Describe(settings)[0]);
    Assert.True(_reader.FindState(settings, settings.Assignments[0]).IsAllowed);

    new DeciderFile(_data.DeciderFile).Save([new(AnasPhone.Account.Id.ToLowerInvariant(), new(2026, 12, 25), 45.9 * 60, null, true)]);
    Assert.Equal("Now for kid: allowed until the time for today is used up. 45 of 120 minutes are used today.", _reader.Describe(settings)[0]);

    new DeciderFile(_data.DeciderFile).Save([new(AnasPhone.Account.Id, new(2026, 12, 25), 120 * 60, At(17), true)]);
    Assert.False(_reader.FindState(settings, settings.Assignments[0]).IsAllowed);
  }

  /// <summary>As if the rules were enabled, as that is what a parent has to know before enabling them.</summary>
  [Fact]
  public void WhatWouldApply_CountsTheUsedTime_AlsoWhileTheRulesAreDisabled()
  {
    var settings = new Settings { TimeZone = Zagreb.Id, Assignments = [AnasPhone] };
    Report(rules: new() { DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 120 } });
    new DeciderFile(_data.DeciderFile).Save([new(AnasPhone.Account.Id, new(2026, 12, 25), 90 * 60, null, true)]);

    Assert.Equal(At(18, 30), _reader.FindState(settings, AnasPhone).LocksAt);
    Assert.Equal("Now for kid: allowed, and nothing is planned. Daily limit of 120 minutes, which only counts while the rules are enabled.", _reader.Describe(settings)[0]);

    new DeciderFile(_data.DeciderFile).Save([new(AnasPhone.Account.Id, new(2026, 12, 25), 120 * 60, At(17), true)]);
    Assert.False(_reader.FindState(settings, AnasPhone).IsAllowed);
    var extra = _reader.FindState(settings, AnasPhone with { ExtraTime = new(At(17), At(19)) });
    Assert.Equal((true, At(19), At(19)), (extra.IsAllowed, extra.LocksAt, extra.ExtraEnds));
  }

  [Fact]
  public void WhetherTheChildsAppHasRun_ComesFromTheDecider()
  {
    Assert.False(_reader.IsWelcomed(AnasPhone));
    new DeciderFile(_data.DeciderFile).Save([new(AnasPhone.Account.Id, default, 0, null, true), new(IvosPhone.Account.Id, default, 0, null, false)]);
    Assert.True(_reader.IsWelcomed(AnasPhone));
    Assert.False(_reader.IsWelcomed(IvosPhone));

    File.WriteAllText(_data.DeciderFile, "damaged");
    Assert.False(_reader.IsWelcomed(AnasPhone));
  }

  [Fact]
  public async Task AReaderThatDoesNotReport_IsNotWaitedForForever()
  {
    Report();
    _reader.Save(new() { TimeZone = Zagreb.Id });

    Assert.Contains("has not reported within 2 minutes", (await Assert.ThrowsAsync<FamilyLinkException>(ReadRules)).Message, StringComparison.Ordinal);
    Assert.Equal("The reader is running, and has not reported yet.", _reader.Status(Zagreb));
  }

  [Fact]
  public async Task WhatWentWrong_IsPassedOn()
  {
    Report(ofAna: new(ReadProblem.NotUnderstood, "Family Link has changed."));
    Assert.Equal("Family Link has changed.", (await Assert.ThrowsAsync<FamilyLinkException>(ReadRules)).Message);
    Assert.EndsWith("failed. Family Link has changed.", _reader.Status(Zagreb), StringComparison.Ordinal);

    // Only missing, as when Family Link is read directly.
    Report(ofAna: ReadFailure.DeviceIsGone);
    Assert.Empty(await ReadRules());
  }

  [Fact]
  public void AReaderThatWasStopped_IsStarted()
  {
    Assert.Null(_reader.EnsureRunning());
    Assert.Empty(_windows.Steps);

    _windows.IsRunning = false;
    Assert.StartsWith("The reader is not running.", _reader.Status(Zagreb), StringComparison.Ordinal);
    Assert.Null(_reader.EnsureRunning());
    Assert.True(_windows.IsRunning);
  }

  /// <summary>A parent has to be able to allow more time, above all then.</summary>
  [Fact]
  public async Task WithABrokenReader_TheLastReadStillCounts_AndMoreTimeCanBeSaved()
  {
    Report(rules: new() { Action = new ParentAction.Lock(At(12)) });
    var settings = new Settings { TimeZone = Zagreb.Id, Assignments = [AnasPhone] };
    _windows.IsRunning = false;
    _windows.FailsAt = "start";

    Assert.Contains("start failed.", _reader.EnsureRunning(), StringComparison.Ordinal);
    Assert.Equal(2, (await _reader.ListChildrenAsync(Token)).Count);
    Assert.False(_reader.FindState(settings, AnasPhone).IsAllowed);
    _windows.Steps.Clear();
    Assert.True(_reader.FindState(settings, AnasPhone with { ExtraTime = new(At(18), At(19)) }).IsAllowed);
    _reader.SaveForDecider(settings with { GracePeriod = new() { ExtendedUntil = At(20) } });

    Assert.Equal(At(20), Settings.Load(_data.SettingsFile).GracePeriod.ExtendedUntil);
    Assert.Empty(_windows.Steps);
  }

  /// <summary>The clock says 18:00, and the reader was last heard of at 17:51 or 17:20.</summary>
  [Fact]
  public void TheEndOfAGracePeriod_IsKnown_WhenOneRuns()
  {
    var settings = new Settings { TimeZone = Zagreb.Id, Assignments = [AnasPhone, IvosPhone] };
    Assert.Null(_reader.FindGraceEnd(settings));
    Report();
    Assert.Null(_reader.FindGraceEnd(settings));

    _lastRead = At(17, 19);
    Report();
    Assert.Equal(At(17, 20, day: 26), _reader.FindGraceEnd(settings));
    Assert.Null(_reader.FindGraceEnd(settings with { GracePeriod = new() { NeedsParentHours = null } }));
  }

  [Fact]
  public async Task SigningIn_StartsFromScratch()
  {
    Report();
    Directory.CreateDirectory(_data.BrowserProfile(BrowserKind.Edge));
    _windows.OnSignIn = _ =>
    {
      Assert.False(Directory.Exists(_data.BrowserProfile(BrowserKind.Edge)));
      Assert.False(File.Exists(_data.FamilyFile));
      return Task.CompletedTask;
    };

    await _reader.SignInAsync(startOver: false, Token);

    Assert.Equal(["stop", "end processes", "user password", "service password", "window", "end processes", "stop", "start"], _windows.Steps);
    Assert.NotNull(_windows.UserPassword);
    Assert.Equal(_windows.UserPassword, _windows.ServicePassword);
  }

  [Theory]
  [InlineData("stop")]
  [InlineData("user password")]
  [InlineData("service password")]
  [InlineData("window")]
  public async Task WhateverFails_TheReaderIsStartedAgain(string step)
  {
    _windows.FailsAt = step;
    // Only the first time, as starting it again stops it first.
    var problem = await Assert.ThrowsAsync<FamilyLinkException>(() => _reader.SignInAsync(startOver: false, Token));

    Assert.Equal(ReadProblem.BrowserFailed, problem.Problem);
    if (step == "stop")
    {
      Assert.Contains("could not be started again", problem.Message, StringComparison.Ordinal);
    }
    else
    {
      Assert.Contains($"{step} failed", problem.Message, StringComparison.Ordinal);
      Assert.Equal("start", _windows.Steps[^1]);
    }
  }

  [Fact]
  public async Task ACancelledSignIn_AlsoStartsTheReaderAgain()
  {
    using var cancel = new CancellationTokenSource();
    _windows.OnSignIn = async token =>
    {
      await cancel.CancelAsync();
      token.ThrowIfCancellationRequested();
    };

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _reader.SignInAsync(startOver: false, cancel.Token));

    Assert.Equal("start", _windows.Steps[^1]);
  }

  [Fact]
  public async Task WithoutTheUser_NothingIsTouched()
  {
    _windows.User = null;

    await Assert.ThrowsAsync<FamilyLinkException>(() => _reader.SignInAsync(startOver: false, Token));

    Assert.Empty(_windows.Steps);
  }

  /// <summary>All questions of <c>--setup</c>, from an empty installation on.</summary>
  [Fact]
  public async Task Setup_WorksFromStartToEnd()
  {
    Report(general: new(ReadProblem.SignedOut, "Nobody has signed in to Google yet."), family: false);
    _windows.OnStart = () => Report();
    var output = new StringWriter();
    var accounts = new OneAccount();
    var setup = new Setup(_reader, accounts, _reader.Save, canOpenWindow: true, new FakeTime(At(18), At(19), _stop), Zagreb, [Zagreb],
      new StringReader("y\ny\n1\n1\n1\n\n0"), output, _reader);

    Assert.True(await setup.RunAsync(new(), Token));

    var saved = Settings.Load(_data.SettingsFile);
    Assert.Equal(Zagreb.Id, saved.TimeZone);
    Assert.Equal("ana-phone", Assert.Single(saved.Assignments).FollowedDevice.Id);
    Assert.Contains("18:00  kid follows Phone 1: allowed, and nothing is planned.", output.ToString(), StringComparison.Ordinal);
    Assert.Contains("  Now for kid: allowed, and nothing is planned.", output.ToString(), StringComparison.Ordinal);
    Assert.Contains("  The decider is running.", output.ToString(), StringComparison.Ordinal);
    Assert.Contains("  The last read at 2026-12-25 17:", output.ToString(), StringComparison.Ordinal);
  }

  private sealed class OneAccount : IWindowsAccounts
  {
    public IReadOnlyList<WindowsAccount> List() => [new("S-1-5-21-1-1-1-1001", "kid", null, IsAdministrator: false)];
  }
}
