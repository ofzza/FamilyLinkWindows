using FamilyLink.Core;
using FamilyLink.Reader;
using Microsoft.Extensions.Logging;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

public sealed class ReaderLoopTests : IDisposable
{
  private readonly string _directory = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;
  private readonly FakeReader _reader = new();
  private readonly FakeLog _log = new();

  private LastRules LastRules => new(Path.Combine(_directory, "last-rules.json"));
  private FamilyFile Family => new(Path.Combine(_directory, "family.json"));

  public void Dispose() => Directory.Delete(_directory, recursive: true);

  private async Task Run(DateTimeOffset end, params Assignment[] assignments)
  {
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    var settings = new Settings { UseFamilyLink = true, TimeZone = Zagreb.Id, Assignments = assignments };
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
      new ReaderLoop(settings, _reader, LastRules, Family, _log).RunAsync(new FakeTime(At(18), end, stop), stop.Token));
  }

  private void FailBetween(DateTimeOffset from, DateTimeOffset to, ReadProblem problem) =>
    _reader.OnRead = now => _reader.Problem = now >= from && now < to ? new(problem, "It does not work.") : null;

  [Fact]
  public async Task TheRulesAndTheFamily_EndUpInFiles()
  {
    _reader.Rules["ana-phone"] = new() { Action = new ParentAction.Lock(At(12)) };

    await Run(At(18, 1), AnasPhone);

    Assert.IsType<ParentAction.Lock>(LastRules.Read()!.FindKnown(AnasPhone)!.Rules.Action);
    Assert.Equal(["Ana", "Ivo"], Family.Load()!.Select(c => c.Name));
    Assert.Equal(["ana-phone", "ana-tablet"], Family.Load()![0].Devices.Select(d => d.Id));
    var last = LastRules.Read()!;
    Assert.Empty(last.AllFailures);
    Assert.Equal(("child-ana", "ana-phone"), (Assert.Single(last.Known).ChildId, last.Known[0].DeviceId));
  }

  /// <summary>The decider would otherwise take a reader that works for one that has stopped.</summary>
  [Fact]
  public async Task EveryAttempt_LeavesASignOfLife()
  {
    FailBetween(At(18, 5), At(20), ReadProblem.Unreachable);

    await Run(At(18, 4), AnasPhone);
    Assert.InRange(LastRules.Read()!.At, At(18), At(18, 1));

    // Every 5 minutes at first, and every minute once it fails.
    await Run(At(18, 7), AnasPhone);
    var last = LastRules.Read()!;
    Assert.InRange(last.At, At(18, 7), At(18, 8));
    Assert.Equal(ReadProblem.Unreachable, Assert.Single(last.AllFailures).Problem);
    // The rules themselves stay, with the start of the grace period.
    Assert.NotNull(LastRules.Read()!.FindKnown(AnasPhone)!.FailingSince);
  }

  [Fact]
  public async Task TheFamily_IsOnlyReadOnceADay()
  {
    var lists = 0;
    _reader.OnList = () => lists++;

    await Run(At(17, day: 26), AnasPhone);
    Assert.Equal(1, lists);

    lists = 0;
    await Run(At(18, 6, day: 26), AnasPhone);
    Assert.Equal(2, lists);
  }

  /// <summary>Right after installing. The parent can sign in at any moment, so it looks again soon.</summary>
  [Fact]
  public async Task BeforeAnybodyHasSignedIn_ItSaysSoOnce_AndKeepsTrying()
  {
    _reader.Problem = new(ReadProblem.SignedOut, "Nobody has signed in to Google yet.");
    var lists = 0;
    _reader.OnList = () => lists++;

    await Run(At(18, 3));

    Assert.InRange(lists, 3, 4);
    Assert.Equal((LogLevel.Warning, "Family Link cannot be read. Nobody has signed in to Google yet. Sign in with --setup."), Assert.Single(_log.Lines));
    Assert.Equal(ReadProblem.SignedOut, LastRules.Read()!.General!.Problem);
    Assert.Null(Family.Load());
  }

  /// <summary>An outage would otherwise fill the event log.</summary>
  [Fact]
  public async Task OnlyChanges_AreLogged_WithoutAnyNames()
  {
    FailBetween(At(18, 5), At(18, 20), ReadProblem.Unreachable);

    await Run(At(18, 40), AnasPhone);

    Assert.Equal(
      [
        (LogLevel.Information, "Reading Family Link works."),
        (LogLevel.Warning, "Family Link cannot be read. It does not work."),
        (LogLevel.Information, "Reading Family Link works."),
      ], _log.Lines);
  }

  [Fact]
  public async Task ADeviceThatIsGone_IsReported_AndTheFamilyIsStillRead()
  {
    _reader.Rules.Remove("ana-phone");

    await Run(At(18, 0), AnasPhone);

    Assert.Contains("does not list this device any more", Assert.Single(_log.Lines).Text, StringComparison.Ordinal);
    Assert.NotNull(Family.Load());
  }

  [Fact]
  public async Task AFileThatCannotBeWritten_DoesNotEndIt()
  {
    Directory.CreateDirectory(Path.Combine(_directory, "last-rules.json", "in the way"));

    await Run(At(18, 11), AnasPhone);

    Assert.Equal(3, _reader.Reads.Count);
    Assert.Single(_log.Lines, l => l.Level == LogLevel.Error);
  }

  [Fact]
  public void AssignmentsWithoutATimeZone_CannotBeFollowed() =>
    Assert.Throws<SettingsException>(() => new ReaderLoop(new() { UseFamilyLink = true, Assignments = [AnasPhone] }, _reader, LastRules, Family, _log));

  /// <summary>Before a sign-in there is nothing to read, and after one was given up, nothing about the family may stay.</summary>
  [Fact]
  public async Task WithoutFamilyLink_ItOpensNoBrowser_AndForgetsWhatItKnew()
  {
    await Run(At(18), AnasPhone);
    _log.Lines.Clear();
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    var rests = ReaderLoop.RunAsync(new() { TimeZone = Zagreb.Id, Assignments = [OnPc] }, () => throw new InvalidOperationException("It wants to read."),
      LastRules, Family, _log, new FakeTime(At(19), At(20), stop), stop.Token);

    Assert.False(rests.IsCompleted);
    await stop.CancelAsync();
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rests);
    Assert.Null(Family.Load());
    Assert.Equal((At(19), null, 0), (LastRules.Read()!.At, LastRules.Read()!.General, LastRules.Read()!.Known.Count));
    Assert.Equal((LogLevel.Information, "Family Link is not used, so there is nothing to read."), Assert.Single(_log.Lines));
  }

  /// <summary>It opens one as soon as there is something to read, and closes it at the end.</summary>
  [Fact]
  public async Task WithFamilyLink_ItReads()
  {
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReaderLoop.RunAsync(new() { UseFamilyLink = true, TimeZone = Zagreb.Id, Assignments = [AnasPhone, OnPc with { Account = IvosPhone.Account }] },
      () => _reader, LastRules, Family, _log, new FakeTime(At(18), At(18, 1), stop), stop.Token));

    // An account that follows nobody is none of its business.
    Assert.Equal(["child-ana"], _reader.Reads);
    Assert.Single(LastRules.Read()!.Known);
  }
}
