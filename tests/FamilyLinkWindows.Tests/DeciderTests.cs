using FamilyLink.Core;
using FamilyLink.Reader;
using Microsoft.Extensions.Logging;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>The reader and the decider together, through real files, minute by minute.</summary>
public sealed class DeciderTests : IDisposable
{
  private sealed class Clock : TimeProvider
  {
    public DateTimeOffset Now { get; set; }
    public override DateTimeOffset GetUtcNow() => Now;
  }

  private const string NeverRead = "allowed, and nothing is planned. What comes from Family Link does not apply yet, as it was never read.";
  private const string OneDay = "They apply until Saturday 21:05, then it would lock.";
  private readonly string _directory = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;
  private readonly FakeReader _reader = new();
  private readonly DataDirectory _data;
  private Settings _settings = new() { TimeZone = Zagreb.Id, UseFamilyLink = true, Assignments = [AnasPhone] };

  /// <summary>When the reader does not run at all.</summary>
  private Func<DateTimeOffset, bool> _isStopped = _ => false;

  public DeciderTests()
  {
    _data = DataDirectory.OfReader(_directory, _directory);
    _reader.Rules["ana-phone"] = Weekly;
  }

  public void Dispose()
  {
    _data.Dispose();
    Directory.Delete(_directory, recursive: true);
  }

  private FakeLog _log = new();

  /// <summary>Starts both, as after a start of Windows, and returns what the decider reports, with the time.</summary>
  private async Task<List<string>> Run(DateTimeOffset start, DateTimeOffset end, Action<DateTimeOffset>? everyMinute = null)
  {
    _settings.Save(_data.SettingsFile);
    var clock = new Clock();
    var reader = new ReaderLoop(_settings, _reader, new(_data.LastRulesFile), new(_data.FamilyFile), new FakeLog());
    reader.Load();
    _log = new();
    var decider = new DeciderLoop(_data, _log, start);
    var nextRead = start;
    List<string> lines = [];
    for (var now = start; now <= end; now = now.AddMinutes(1))
    {
      clock.Now = now;
      everyMinute?.Invoke(now);
      if (now >= nextRead && !_isStopped(now))
      {
        nextRead = now + await reader.ReadAsync(clock, TestContext.Current.CancellationToken);
      }
      var before = _log.Lines.Count;
      decider.Look(now);
      lines.AddRange(_log.Lines.Skip(before).Select(l => $"{now.ToOffset(TimeSpan.FromHours(1)):HH:mm} {l.Text}"));
    }
    return lines;
  }

  private void FailBetween(DateTimeOffset from, DateTimeOffset to, ReadProblem problem = ReadProblem.Unreachable) =>
    _reader.OnRead = now => _reader.Problem = now >= from && now < to ? new(problem, "It does not work.") : null;

  /// <summary>Bedtime starts between two reads, and must not wait for the next one.</summary>
  [Fact]
  public async Task OnlyChanges_AreReported_AndInTime()
  {
    Assert.Equal(
      [
        "21:22 kid: allowed until 21:30, then bedtime until 07:00.",
        "21:30 kid: would lock: bedtime until 07:00.",
        "07:00 kid: allowed until 21:30, then bedtime until 07:00.",
      ], await Run(At(21, 22), At(7, 30, day: 26)));
  }

  [Fact]
  public async Task AChangeInFamilyLink_IsReportedAfterTheNextRead()
  {
    var lines = await Run(At(18), At(18, 12), now => _reader.Rules["ana-phone"] = now >= At(18, 3) ? new() { Action = new ParentAction.Lock(At(12)) } : new());

    Assert.Equal(["18:00 kid: allowed, and nothing is planned.", "18:05 kid: would lock: locked by a parent, until a parent unlocks it."], lines);
  }

  /// <summary>Every user of the PC can read the event log.</summary>
  [Fact]
  public async Task OnlyTheWindowsAccount_IsNamed()
  {
    _settings = _settings with { Assignments = [AnasPhone, IvosPhone] };
    FailBetween(At(18, 5), At(18, 30), ReadProblem.SignedOut);
    _isStopped = now => now >= At(18, 40);

    var lines = await Run(At(18), At(19, 30));

    Assert.Contains(lines, l => l.Contains(" ivo: ", StringComparison.Ordinal));
    foreach (var name in new[] { "Ana", "Ivo", "Phone", "ana-phone", "child-" })
    {
      Assert.DoesNotContain(lines, l => l.Contains(name, StringComparison.Ordinal));
    }
  }

  [Fact]
  public async Task AProblemWithOneChild_DoesNotStopTheOthers()
  {
    _settings = _settings with { Assignments = [AnasPhone, IvosPhone] };
    _reader.Problem = new(ReadProblem.NotUnderstood, "Something has changed.");
    _reader.ProblemOnlyFor = "child-ana";

    Assert.Equal(
      [
        $"18:00 kid: {NeverRead} Something has changed.",
        "18:00 ivo: allowed, and nothing is planned.",
      ], await Run(At(18), At(18)));
  }

  [Fact]
  public async Task WhatIsSwitchedOff_IsLeftOut()
  {
    _reader.Rules["ana-phone"] = Weekly with
    {
      Action = new ParentAction.Lock(At(12)),
      DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 60 },
      // Switches school time on by itself.
      ScheduleChanges = [new(ScheduleKind.SchoolTime, new(2026, 12, 25), true, new(17, 0), new(20, 0))],
    };
    async Task<string> With(Assignment assignment)
    {
      _settings = _settings with { Assignments = [assignment] };
      return Assert.Single(await Run(At(18), At(18)))["18:00 kid: ".Length..];
    }
    var quiet = AnasPhone.WithSource(RuleKind.DailyLimit, Source.Off) with { FamilyLinkActions = false };

    Assert.Equal("would lock: locked by a parent, until a parent unlocks it. Daily limit of 60 minutes, which only the installed program applies.", await With(AnasPhone));
    Assert.Equal("allowed until 21:30, then bedtime until 07:00.", await With(quiet));
    Assert.Equal("allowed, and nothing is planned.", await With(quiet.WithSource(RuleKind.Bedtime, Source.Off) with { FamilyLinkActions = true, ParentAction = new ParentAction.Unlock(At(13)) }));
    Assert.Equal("would lock: school time until 20:00.", await With(quiet.WithSource(RuleKind.SchoolTime, Source.FamilyLink)));
  }

  [Fact]
  public async Task WithoutANetwork_TheLastKnownRulesApply()
  {
    FailBetween(At(21, 5), At(21, 32));

    Assert.Equal(
      [
        "21:00 kid: allowed until 21:30, then bedtime until 07:00.",
        $"21:05 kid: allowed until 21:30, then bedtime until 07:00. It does not work. The last known rules are from 21:00. {OneDay}",
        $"21:30 kid: would lock: bedtime until 07:00. It does not work. The last known rules are from 21:00. {OneDay}",
        "21:32 kid: would lock: bedtime until 07:00.",
      ], await Run(At(21), At(21, 33)));
  }

  [Fact]
  public async Task WhenTheGracePeriodEnds_ItWouldLock_UntilAReadWorks()
  {
    _reader.Rules["ana-phone"] = new();
    _settings = _settings with { GracePeriod = new() { NeedsParentHours = 1, OfflineHours = null } };
    FailBetween(At(21, 5), At(22, 7), ReadProblem.SignedOut);

    Assert.Equal(
      [
        "21:00 kid: allowed, and nothing is planned.",
        "21:05 kid: allowed until 22:05, then locked until the rules can be read again. It does not work. Sign in with --setup. The last known rules are from 21:00. They apply until 22:05, then it would lock.",
        "22:05 kid: would lock: locked until the rules can be read again. It does not work. Sign in with --setup. The last known rules are from 21:00. Their grace period is over.",
        "22:07 kid: allowed, and nothing is planned.",
      ], await Run(At(21), At(22, 8)));
  }

  /// <summary>Everything but the network needs a parent, and so do rules without the device.</summary>
  [Theory]
  [InlineData(ReadProblem.Unreachable, "without a time limit")]
  [InlineData(ReadProblem.SignedOut, "Their grace period is over")]
  [InlineData(ReadProblem.NotUnderstood, "Their grace period is over")]
  [InlineData(ReadProblem.BrowserFailed, "Their grace period is over")]
  [InlineData(null, "Their grace period is over")]
  public async Task TheReason_DecidesWhichGracePeriodCounts(ReadProblem? problem, string expected)
  {
    _settings = _settings with { GracePeriod = new() { OfflineHours = null, NeedsParentHours = 0 } };
    if (problem is { } known)
    {
      FailBetween(At(21, 5), At(23), known);
    }
    else
    {
      _reader.OnRead = now => _ = now >= At(21, 5) && _reader.Rules.Remove("ana-phone");
    }

    Assert.Contains(expected, (await Run(At(21), At(21, 6)))[1], StringComparison.Ordinal);
  }

  /// <summary>Otherwise a child could restart the PC to start the grace period again, or to get out of a lock.</summary>
  [Fact]
  public async Task ARestart_KeepsTheRulesAndTheEnd_AndGivesNoTime()
  {
    FailBetween(At(21, 5), At(0, day: 28));
    await Run(At(21), At(21, 6));

    Assert.StartsWith("21:40 kid: would lock: bedtime until 07:00.", (await Run(At(21, 40), At(21, 41)))[0], StringComparison.Ordinal);
    Assert.EndsWith("They apply until 21:05, then it would lock.", (await Run(At(12, day: 26), At(12, day: 26)))[0], StringComparison.Ordinal);
    // This grace period has ended while the reader reported, so the time to start does not apply.
    Assert.StartsWith("21:10 kid: would lock: locked until the rules can be read again.", (await Run(At(21, 10, day: 26), At(21, 10, day: 26)))[0], StringComparison.Ordinal);
  }

  /// <summary>Setup is not finished before the first read, and a mistake in it must not lock the PC.</summary>
  [Fact]
  public async Task RulesThatWereNeverRead_RestrictNothing()
  {
    _settings = _settings with { GracePeriod = new() { OfflineHours = 0, NeedsParentHours = 0 } };
    FailBetween(At(0), At(0, day: 28));

    Assert.Equal([$"21:00 kid: {NeverRead} It does not work."], await Run(At(21), At(23)));
  }

  [Fact]
  public async Task AReaderThatStops_StartsTheGracePeriodAtItsLastSign()
  {
    _reader.Rules["ana-phone"] = new();
    _settings = _settings with { GracePeriod = new() { NeedsParentHours = 1, OfflineHours = null } };
    _isStopped = now => now > At(18, 5) && now < At(19, 10);

    var lines = await Run(At(18), At(19, 12));

    Assert.Equal(
      [
        "18:00 kid: allowed, and nothing is planned.",
        "18:21 The reader has not reported for too long. It may have stopped.",
        "18:21 kid: allowed until 19:05, then locked until the rules can be read again. The reader has not reported for too long. The last known rules are from 18:05. They apply until 19:05, then it would lock.",
        "19:05 kid: would lock: locked until the rules can be read again. The reader has not reported for too long. The last known rules are from 18:05. Their grace period is over.",
        "19:10 The reader reports again.",
        "19:10 kid: allowed, and nothing is planned.",
      ], lines);
  }

  /// <summary>Every restart gives this much, so it has to stay short.</summary>
  [Theory]
  [InlineData(2)]
  [InlineData(0)]
  public async Task WithABrokenReader_ARestartOnlyGivesTheTimeToStart(int minutes)
  {
    _reader.Rules["ana-phone"] = new();
    _settings = _settings with { GracePeriod = new() { ReaderStartMinutes = minutes } };
    await Run(At(18), At(18));
    _isStopped = _ => true;

    var lines = await Run(At(18, 1, day: 26), At(18, 10, day: 26));

    var locks = lines.Single(l => l.Contains("would lock: locked until", StringComparison.Ordinal));
    Assert.StartsWith($"18:{1 + minutes:00} kid:", locks, StringComparison.Ordinal);
  }

  /// <summary>After a holiday, nothing is wrong.</summary>
  [Fact]
  public async Task APCThatWasOffForLong_DoesNotLock_WhenTheReaderReportsInTime()
  {
    _reader.Rules["ana-phone"] = new();
    await Run(At(18), At(18));
    _isStopped = now => now < At(12, 1, day: 30);

    Assert.Equal(["12:00 kid: allowed, and nothing is planned."], await Run(At(12, day: 30), At(12, 30, day: 30)));
  }

  /// <summary>The attempt itself is a sign of life, and only starts the grace period.</summary>
  [Fact]
  public async Task APCThatWasOffForLong_AndIsOffline_GetsAWholeGracePeriod()
  {
    _reader.Rules["ana-phone"] = new();
    await Run(At(18), At(18));
    FailBetween(At(0, day: 30), At(0, day: 31));

    Assert.Contains("They apply until Thursday 12:00", Assert.Single(await Run(At(12, day: 30), At(12, 30, day: 30))), StringComparison.Ordinal);
  }

  /// <summary>Otherwise a broken reader would look fine until that time has come.</summary>
  [Fact]
  public async Task ATimeInTheFuture_IsNoSignOfLife()
  {
    _reader.Rules["ana-phone"] = new();
    await Run(At(18, day: 28), At(18, day: 28));
    _isStopped = _ => true;

    Assert.StartsWith("18:02 kid: would lock", (await Run(At(18), At(18, 5)))[^1], StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("damaged")]
  [InlineData(null)]
  public async Task WithoutAUsableFile_TheRulesInMemoryStay(string? content)
  {
    _isStopped = now => now > At(21);

    var lines = await Run(At(21), At(21, 31), now =>
    {
      if (now == At(21, 5))
      {
        File.Delete(_data.LastRulesFile);
        if (content is not null)
        {
          File.WriteAllText(_data.LastRulesFile, content);
        }
      }
    });

    Assert.StartsWith("21:30 kid: would lock: bedtime until 07:00.", lines[^1], StringComparison.Ordinal);
    // Mentioned once, and not every few seconds.
    Assert.Equal(content is null ? 0 : 1, _log.Lines.Count(l => l.Level == LogLevel.Error));
  }

  [Fact]
  public async Task ADamagedFileAtTheStart_RestrictsNothing_UntilTheNextRead()
  {
    File.WriteAllText(_data.LastRulesFile, "damaged");
    _isStopped = now => now < At(22, 1);

    var lines = await Run(At(22), At(22, 1));

    Assert.Contains("cannot be used", lines[0], StringComparison.Ordinal);
    Assert.StartsWith($"22:00 kid: {NeverRead}", lines[1], StringComparison.Ordinal);
    Assert.Equal("22:01 kid: would lock: bedtime until 07:00.", lines[^1]);
  }

  [Fact]
  public async Task ChangedSettings_ApplyAtOnce_AndDamagedOnesDoNot()
  {
    var lines = await Run(At(22), At(22, 3), now =>
    {
      if (now == At(22, 1))
      {
        File.WriteAllText(_data.SettingsFile, "damaged");
      }
      else if (now == At(22, 2))
      {
        (_settings with { Assignments = [AnasPhone.WithSource(RuleKind.Bedtime, Source.Off)] }).Save(_data.SettingsFile);
      }
    });

    Assert.Equal("22:00 kid: would lock: bedtime until 07:00.", lines[0]);
    Assert.Contains("cannot be used", lines[1], StringComparison.Ordinal);
    Assert.Equal(["22:02 kid: allowed, and nothing is planned."], lines[2..]);
  }

  /// <summary>The reader rests then, and what it has left before must not matter either.</summary>
  [Fact]
  public async Task WithoutFamilyLink_TheRulesOfThePCApply_AndNoReaderIsMissed()
  {
    _settings = new() { TimeZone = Zagreb.Id, Assignments = [OnPc.WithSource(RuleKind.DailyLimit, Source.Off)], GracePeriod = new() { OfflineHours = 0, NeedsParentHours = 0 } };
    _isStopped = _ => true;

    Assert.Equal(
      [
        "21:00 kid: allowed until 21:30, then bedtime until 07:00.",
        "21:30 kid: would lock: bedtime until 07:00.",
        "07:00 kid: allowed until 21:30, then bedtime until 07:00.",
      ], await Run(At(21), At(8, day: 26)));
    Assert.DoesNotContain(_log.Lines, l => l.Level >= LogLevel.Warning);
  }

  /// <summary>Otherwise a parent would have to wait for Google before bedtime applies.</summary>
  [Fact]
  public async Task BeforeTheFirstRead_WhatIsSetOnThePCAppliesAlready()
  {
    _settings = _settings with { Assignments = [OnPc.WithSource(RuleKind.DailyLimit, Source.FamilyLink) with { Follows = AnasPhone.Follows }] };
    FailBetween(At(0), At(0, day: 28), ReadProblem.SignedOut);

    var lines = await Run(At(22), At(22, 1));

    Assert.Equal("22:00 kid: would lock: bedtime until 07:00. What comes from Family Link does not apply yet, as it was never read. It does not work. Sign in with --setup.", Assert.Single(lines));
  }

  /// <summary>A child could otherwise unplug the network to get rid of what comes from Family Link.</summary>
  [Fact]
  public async Task OneRuleFromFamilyLink_IsEnoughForAGracePeriod()
  {
    _settings = _settings with { GracePeriod = new() { OfflineHours = 1 }, Assignments = [OnPc.WithSource(RuleKind.DailyLimit, Source.FamilyLink) with { Follows = AnasPhone.Follows }, IvosPhone with { Follows = null, FamilyLinkActions = false, Bedtime = new(), DailyLimit = new() }] };
    FailBetween(At(18, 5), At(0, day: 28));

    var lines = await Run(At(18), At(19, 6));

    Assert.StartsWith("19:05 kid: would lock: locked until the rules can be read again.", lines[^1], StringComparison.Ordinal);
    Assert.Equal("18:00 ivo: allowed, and nothing is planned.", Assert.Single(lines, l => l.Contains(" ivo: ", StringComparison.Ordinal)));
  }
}
