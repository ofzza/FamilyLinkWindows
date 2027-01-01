using System.Text.Json;
using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows.Tests;

public sealed class LastRulesTests : IDisposable
{
  private static readonly Assignment Kid = Samples.AnasPhone;
  private readonly string _directory = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;

  private string Path => System.IO.Path.Combine(_directory, "last-rules.json");

  public void Dispose() => Directory.Delete(_directory, recursive: true);

  private void Save(KnownRules known, ReadFailure? failure = null) => new LastRules(Path).Save(
    new Dictionary<Assignment, KnownRules> { [Kid] = known },
    new(At(19), null, failure is null ? new Dictionary<Assignment, ReadFailure>() : new() { [Kid] = failure }));

  private static DateTimeOffset At(int hour, int minute = 0) => Samples.At(hour, minute);

  /// <summary>Every kind of rule, so that none can get lost in the file.</summary>
  private static ScreenTimeRules Everything(ParentAction? action) => new()
  {
    BedtimeOn = true,
    SchoolTimeOn = true,
    Windows = [new(ScheduleKind.Bedtime, DayOfWeek.Friday, new(22, 0), new(7, 0)), new(ScheduleKind.SchoolTime, DayOfWeek.Monday, new(8, 5), new(13, 0), Enabled: false)],
    ScheduleChanges = [new(ScheduleKind.Bedtime, new(2026, 12, 25), true, new(23, 0), new(8, 0)), new(ScheduleKind.SchoolTime, new(2026, 12, 24), false)],
    DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 120, [DayOfWeek.Sunday] = 0 },
    DailyLimitChanges = new Dictionary<DateOnly, int?> { [new(2026, 12, 25)] = 30, [new(2026, 12, 26)] = null },
    LimitResetsAt = new(4, 0),
    Action = action,
  };

  public static TheoryData<int> Actions => [0, 1, 2, 3];

  [Theory]
  [MemberData(nameof(Actions))]
  public void WhatIsSaved_IsLoadedAgain(int action)
  {
    ParentAction?[] actions = [null, new ParentAction.Lock(At(12)), new ParentAction.Unlock(At(17)), new ParentAction.Bonus(At(17), TimeSpan.FromMinutes(45))];
    var known = new KnownRules(Everything(actions[action]), At(18)).Failed(At(18, 5), needsParent: true);

    Save(known);
    var loaded = new LastRules(Path).Read()!.FindKnown(Kid)!;

    Assert.Equal((known.ReadAt, known.FailingSince, known.NeedsParent, known.Rules.Action), (loaded.ReadAt, loaded.FailingSince, loaded.NeedsParent, loaded.Rules.Action));
    Assert.Equal(known.Rules.Windows, loaded.Rules.Windows);
    Assert.Equal(known.Rules.ScheduleChanges, loaded.Rules.ScheduleChanges);
    Assert.Equal(known.Rules.DailyLimits, loaded.Rules.DailyLimits);
    Assert.Equal(known.Rules.DailyLimitChanges, loaded.Rules.DailyLimitChanges);
    // Extra time belongs to the settings, and would come back from here after its end.
    Assert.DoesNotContain("extra", File.ReadAllText(Path), StringComparison.OrdinalIgnoreCase);
    // Everything else, including what is added later.
    Assert.Equal(JsonSerializer.Serialize(known.Rules), JsonSerializer.Serialize(loaded.Rules));
  }

  [Fact]
  public void WithoutAFile_NothingIsKnown() => Assert.Null(new LastRules(Path).Read());

  [Fact]
  public void AnotherAccountChildOrDevice_StartsWithoutRules()
  {
    Save(new(new(), At(18)));
    KnownRules? Load(Assignment assignment) => new LastRules(Path).Read()!.FindKnown(assignment);

    Assert.Null(Load(Kid with { Account = new("S-1-5-21-1-1-1-1009", "kid") }));
    Assert.Null(Load(Kid with { Follows = Kid.Follows! with { Child = new("child-ivo", "Ana") } }));
    Assert.Null(Load(Kid with { Follows = Kid.Follows! with { Device = new("ana-tablet", "Phone 1") } }));
    Assert.Null(Load(Samples.OnPc));
    // A new name or another source does not make it somebody else.
    Assert.NotNull(Load((Kid with { Account = Kid.Account with { Name = "ana" } }).WithSource(RuleKind.Bedtime, Source.Off)));
  }

  [Fact]
  public void TheFile_HoldsNoNames()
  {
    Save(new(new(), At(18)));

    var text = File.ReadAllText(Path);
    Assert.DoesNotContain("Phone 1", text, StringComparison.Ordinal);
    Assert.DoesNotContain("\"Ana\"", text, StringComparison.Ordinal);
    Assert.DoesNotContain("\"kid\"", text, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("")]
  [InlineData("null")]
  [InlineData("""{ "version": 3, "ent""")]
  [InlineData("""{ "version": 3 }""")]
  [InlineData("""{ "version": 2, "entries": [], "lastAttempt": null }""")]
  [InlineData("""{ "version": 3, "entries": [], "lastAttempt": null, "more": 1 }""")]
  public void AnUnusableFile_IsReported_AndReplaced(string text)
  {
    File.WriteAllText(Path, text);
    var lastRules = new LastRules(Path);

    Assert.Contains(Path, Assert.Throws<SettingsException>(() => lastRules.Read()).Message, StringComparison.Ordinal);
    Assert.Null(lastRules.TryRead());
    Save(new(new(), At(18)));

    Assert.NotNull(lastRules.Read()!.FindKnown(Kid));
  }

  [Fact]
  public void HowTheLastReadWent_IsKept()
  {
    var failure = new ReadFailure(ReadProblem.SignedOut, "The Google sign-in has expired.");
    Save(new(new(), At(18)), failure);

    var report = new LastRules(Path).Read()!;

    Assert.Equal(At(19), report.At);
    Assert.Equal(failure, report.FindFailure(Kid));
    Assert.Null(report.FindFailure(Kid with { Follows = Kid.Follows! with { Device = new("ana-tablet", "Tablet 2") } }));
  }

  /// <summary>A reader that lost its file must not make the decider forget the rules too.</summary>
  [Fact]
  public void AReportWithoutRules_KeepsTheEarlierOnes_AndTheirGracePeriodStarts()
  {
    var earlier = new RulesReport(At(18), null, [new("id", "child", "device", new(Everything(null), At(18)))], []);
    var later = new RulesReport(At(19), null, [], [new("ID", "child", "device", ReadFailure.DeviceIsGone)]);

    var kept = Assert.Single(later.KeepFrom(earlier).Known).Known;

    Assert.Equal((At(18), At(19), true), (kept.ReadAt, kept.FailingSince, kept.NeedsParent));
    Assert.Same(earlier, earlier.KeepFrom(null));
    Assert.Equal(earlier.Known, earlier.KeepFrom(later).Known);
  }
}
