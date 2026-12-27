using System.Text.Json;
using FamilyLink.Core;

namespace FamilyLinkWindows.Tests;

public sealed class LastRulesTests : IDisposable
{
  private static readonly Assignment Kid = DryRunTests.AnasPhone;
  private readonly string _directory = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;

  private string Path => System.IO.Path.Combine(_directory, "last-rules.json");

  public void Dispose() => Directory.Delete(_directory, recursive: true);

  private static DateTimeOffset At(int hour, int minute = 0) => DryRunTests.At(hour, minute);

  /// <summary>Every kind of rule, so that none can get lost in the file.</summary>
  private static ScreenTimeRules Everything(ParentAction? action) => new()
  {
    BedtimeOn = true,
    SchoolTimeOn = true,
    Windows = [new(ScheduleKind.Bedtime, DayOfWeek.Friday, new(22, 0), new(7, 0)), new(ScheduleKind.SchoolTime, DayOfWeek.Monday, new(8, 5), new(13, 0), Enabled: false)],
    ScheduleChanges = [new(ScheduleKind.Bedtime, new(2026, 12, 25), true, new(23, 0), new(8, 0)), new(ScheduleKind.SchoolTime, new(2026, 12, 24), false)],
    DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 120, [DayOfWeek.Sunday] = 0 },
    DailyLimitChanges = new Dictionary<DateOnly, int> { [new(2026, 12, 25)] = 30 },
    LimitResetsAt = new(4, 0),
    Action = action,
  };

  public static TheoryData<int> Actions => [0, 1, 2, 3];

  [Theory]
  [MemberData(nameof(Actions))]
  public void WhatIsSaved_IsLoadedAgain(int action)
  {
    ParentAction?[] actions = [null, new ParentAction.Lock(), new ParentAction.Unlock(At(17)), new ParentAction.Bonus(At(17), TimeSpan.FromMinutes(45))];
    var known = new KnownRules(Everything(actions[action]), At(18)).Failed(At(18, 5), needsParent: true);

    new LastRules(Path).Save(new Dictionary<Assignment, KnownRules> { [Kid] = known });
    var loaded = Assert.Single(new LastRules(Path).Load([Kid])).Value;

    Assert.Equal((known.ReadAt, known.FailingSince, known.NeedsParent, known.Rules.Action), (loaded.ReadAt, loaded.FailingSince, loaded.NeedsParent, loaded.Rules.Action));
    Assert.Equal(known.Rules.Windows, loaded.Rules.Windows);
    Assert.Equal(known.Rules.ScheduleChanges, loaded.Rules.ScheduleChanges);
    Assert.Equal(known.Rules.DailyLimits, loaded.Rules.DailyLimits);
    Assert.Equal(known.Rules.DailyLimitChanges, loaded.Rules.DailyLimitChanges);
    // Everything else, including what is added later.
    Assert.Equal(JsonSerializer.Serialize(known.Rules), JsonSerializer.Serialize(loaded.Rules));
  }

  [Fact]
  public void WithoutAFile_NothingIsKnown() => Assert.Empty(new LastRules(Path).Load([Kid]));

  [Fact]
  public void AnotherAccountChildOrDevice_StartsWithoutRules()
  {
    new LastRules(Path).Save(new Dictionary<Assignment, KnownRules> { [Kid] = new(new(), At(18)) });
    Dictionary<Assignment, KnownRules> Load(Assignment assignment) => new LastRules(Path).Load([assignment]);

    Assert.Empty(Load(Kid with { Account = new("S-1-5-21-1-1-1-1009", "kid") }));
    Assert.Empty(Load(Kid with { Child = new("child-ivo", "Ana") }));
    Assert.Empty(Load(Kid with { FollowedDevice = new("ana-tablet", "Phone 1") }));
    // A new name or another switch does not make it somebody else.
    Assert.Single(Load(Kid with { Account = Kid.Account with { Name = "ana" }, Enforce = new() { Bedtime = false } }));
  }

  [Fact]
  public void TheFile_HoldsNoNames()
  {
    new LastRules(Path).Save(new Dictionary<Assignment, KnownRules> { [Kid] = new(new(), At(18)) });

    var text = File.ReadAllText(Path);
    Assert.DoesNotContain("Phone 1", text, StringComparison.Ordinal);
    Assert.DoesNotContain("\"Ana\"", text, StringComparison.Ordinal);
    Assert.DoesNotContain("\"kid\"", text, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("")]
  [InlineData("null")]
  [InlineData("""{ "version": 1, "ent""")]
  [InlineData("""{ "version": 1 }""")]
  [InlineData("""{ "version": 2, "entries": [] }""")]
  [InlineData("""{ "version": 1, "entries": [], "more": 1 }""")]
  public void AnUnusableFile_IsReported_AndReplaced(string text)
  {
    File.WriteAllText(Path, text);
    var lastRules = new LastRules(Path);

    Assert.Contains(Path, Assert.Throws<SettingsException>(() => lastRules.Load([Kid])).Message, StringComparison.Ordinal);
    lastRules.Save(new Dictionary<Assignment, KnownRules> { [Kid] = new(new(), At(18)) });

    Assert.Single(new LastRules(Path).Load([Kid]));
  }

  /// <summary>It runs all day, and usually nothing changes between two reads.</summary>
  [Fact]
  public void TheFile_IsOnlyWrittenWhenThatIsWorthIt()
  {
    var lastRules = new LastRules(Path);
    bool Writes(KnownRules known)
    {
      File.Delete(Path);
      lastRules.Save(new Dictionary<Assignment, KnownRules> { [Kid] = known });
      return File.Exists(Path);
    }

    Assert.True(Writes(new(Everything(null), At(12))));
    Assert.False(Writes(new(Everything(null), At(12, 5))));
    Assert.True(Writes(new(Everything(new ParentAction.Lock()), At(12, 10))));
    Assert.False(Writes(new(Everything(new ParentAction.Lock()), At(13, 9))));
    Assert.True(Writes(new(Everything(new ParentAction.Lock()), At(13, 10))));
    var failed = new KnownRules(Everything(new ParentAction.Lock()), At(13, 10)).Failed(At(13, 15), needsParent: false);
    Assert.True(Writes(failed));
    Assert.False(Writes(failed.Failed(At(13, 16), needsParent: false)));
    Assert.True(Writes(failed.Failed(At(13, 17), needsParent: true)));
  }
}
