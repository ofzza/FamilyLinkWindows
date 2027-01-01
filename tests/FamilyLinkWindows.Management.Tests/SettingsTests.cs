using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows.Tests;

public sealed class SettingsTests : IDisposable
{
  private readonly string _directory = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;

  private string File => Path.Combine(_directory, "settings.json");

  public void Dispose() => Directory.Delete(_directory, recursive: true);

  [Fact]
  public void WithoutAFile_NothingIsSetUp()
  {
    var settings = Settings.Load(File);

    Assert.Empty(settings.Assignments);
    Assert.Equal(5, settings.ReadEveryMinutes);
    Assert.Equal(BrowserKind.Edge, settings.Browser);
  }

  /// <summary>Parents can change this file by hand, and every installed version has to understand it, so its form must not change.</summary>
  [Fact]
  public void TheFile_CanBeReadAndChangedByHand()
  {
    var kid = Samples.OnPc.WithSource(RuleKind.SchoolTime, Source.Off).WithSource(RuleKind.DailyLimit, Source.FamilyLink);
    new Settings
    {
      TimeZone = "Europe/Zagreb",
      UseFamilyLink = true,
      Assignments = [kid with { Follows = new(new("child-ana", "Šime"), new("ana-phone", "Phone 1")), ParentAction = new ParentAction.Lock(new(2026, 12, 25, 18, 0, 0, TimeSpan.Zero)) }],
    }.Save(File);

    Assert.Equal("""
      {
        "useFamilyLink": true,
        "readEveryMinutes": 5,
        "browser": "edge",
        "timeZone": "Europe/Zagreb",
        "dayBegins": "06:00:00",
        "gracePeriod": {
          "offlineHours": 24,
          "needsParentHours": 24,
          "readerStartMinutes": 2,
          "extendedUntil": null
        },
        "timing": {
          "decideEverySeconds": 5,
          "checkSessionsEveryMilliseconds": 250,
          "warnMinutesBefore": [
            15,
            5,
            1
          ],
          "askForParentAfterMinutes": 30,
          "askForParentEveryMinutes": 60,
          "pauseAfterMinutes": 5
        },
        "assignments": [
          {
            "account": {
              "id": "S-1-5-21-1-1-1-1001",
              "name": "kid"
            },
            "follows": {
              "child": {
                "id": "child-ana",
                "name": "Šime"
              },
              "device": {
                "id": "ana-phone",
                "name": "Phone 1"
              }
            },
            "enabled": false,
            "bedtime": {
              "source": "pc",
              "onPc": "daily 21:30-07:00"
            },
            "schoolTime": {
              "source": "off",
              "onPc": "none"
            },
            "dailyLimit": {
              "source": "familyLink",
              "onPc": "daily 2h"
            },
            "familyLinkActions": false,
            "parentAction": {
              "kind": "lock",
              "at": "2026-12-25T18:00:00+00:00"
            },
            "extraTime": null
          }
        ],
        "parents": null
      }
      """.ReplaceLineEndings("\n"), System.IO.File.ReadAllText(File).ReplaceLineEndings("\n"));
  }

  [Fact]
  public void WhatIsSaved_IsLoadedAgain()
  {
    var assignment = Samples.AnasPhone.WithSource(RuleKind.Bedtime, Source.Pc).WithOnPc(RuleKind.Bedtime, "sun-thu 21:00-07:00, sat 23:00-09:00").WithOnPc(RuleKind.DailyLimit, "mon 0m, fri 1h 30m") with { Enabled = true, ParentAction = new ParentAction.Unlock(Samples.At(17)), ExtraTime = new(Samples.At(18), Samples.At(20)) };
    new Settings().Save(File);
    new Settings { ReadEveryMinutes = 1, Browser = BrowserKind.Chrome, UseFamilyLink = true, Assignments = [assignment] }.Save(File);

    var settings = Settings.Load(File);

    Assert.Equal((1, BrowserKind.Chrome), (settings.ReadEveryMinutes, settings.Browser));
    Assert.Equal([assignment], settings.Assignments);
    Assert.Equal([File], Directory.GetFiles(_directory));
  }

  /// <summary>A typing mistake must not quietly switch something off, or on.</summary>
  [Theory]
  [InlineData("")]
  [InlineData("null")]
  [InlineData("{ ")]
  [InlineData("""{ "readEveryMinute": 5 }""")]
  [InlineData("""{ "readEveryMinutes": 0 }""")]
  [InlineData("""{ "readEveryMinutes": "5" }""")]
  [InlineData("""{ "browser": "firefox" }""")]
  [InlineData("""{ "dayBegins": "morning" }""")]
  [InlineData("""{ "assignments": null }""")]
  [InlineData("""{ "timeZone": "Zagreb" }""")]
  [InlineData("""{ "gracePeriod": null }""")]
  [InlineData("""{ "gracePeriod": { "offlineHours": -1 } }""")]
  [InlineData("""{ "gracePeriod": { "needsParentHours": 8761 } }""")]
  [InlineData("""{ "gracePeriod": { "needsParentHours": "unlimited" } }""")]
  [InlineData("""{ "gracePeriod": { "extendedUntil": "tomorrow" } }""")]
  [InlineData("""{ "timing": { "decideEverySeconds": 0 } }""")]
  [InlineData("""{ "timing": { "decideEverySeconds": 61 } }""")]
  [InlineData("""{ "timing": { "checkSessionsEveryMilliseconds": 99 } }""")]
  [InlineData("""{ "timing": { "checkSessionsEveryMilliseconds": 5001 } }""")]
  [InlineData("""{ "timing": { "warnMinutesBefore": [15, 0] } }""")]
  [InlineData("""{ "timing": { "warnMinutesBefore": [1441] } }""")]
  [InlineData("""{ "timing": { "warnMinutesBefore": null } }""")]
  [InlineData("""{ "timing": { "warnMinutesBefore": [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11] } }""")]
  [InlineData("""{ "timing": { "askForParentAfterMinutes": -1 } }""")]
  [InlineData("""{ "timing": { "askForParentEveryMinutes": 0 } }""")]
  [InlineData("""{ "timing": { "pauseAfterMinutes": 0 } }""")]
  [InlineData("""{ "timing": { "pauseAfterMinutes": 1441 } }""")]
  [InlineData("""{ "assignments": [{ "follows": null }] }""")]
  [InlineData("""{ "assignments": [{ "account": { "id": "1", "name": "kid" }, "follows": { "child": { "id": "1", "name": "Ana" } } }] }""")]
  [InlineData("""{ "assignments": [{ "account": { "id": "1", "name": "kid" }, "bedtime": { "source": "phone" } }] }""")]
  [InlineData("""{ "assignments": [{ "account": { "id": "1", "name": "kid" }, "bedtime": { "onPc": "daily 21:00" } }] }""")]
  [InlineData("""{ "assignments": [{ "account": { "id": "1", "name": "kid" }, "dailyLimit": { "onPc": 120 } }] }""")]
  [InlineData("""{ "assignments": [{ "account": { "id": "1", "name": "kid" }, "parentAction": { "kind": "sleep", "at": "2026-12-25T18:00:00Z" } }] }""")]
  // It takes something from Family Link, without a device to follow, or without a sign-in.
  [InlineData("""{ "useFamilyLink": true, "assignments": [{ "account": { "id": "1", "name": "kid" }, "bedtime": { "source": "familyLink" } }] }""")]
  [InlineData("""{ "assignments": [{ "account": { "id": "1", "name": "kid" }, "follows": { "child": { "id": "1", "name": "Ana" }, "device": { "id": "1", "name": "Phone" } }, "familyLinkActions": true }] }""")]
  // Its end is before its beginning, or is more than two days later.
  [InlineData("""{ "assignments": [{ "account": { "id": "1", "name": "kid" }, "extraTime": { "givenAt": "2026-12-25T18:00:00Z", "until": "2026-12-25T17:00:00Z" } }] }""")]
  [InlineData("""{ "assignments": [{ "account": { "id": "1", "name": "kid" }, "extraTime": { "givenAt": "2026-12-25T18:00:00Z", "until": "2026-12-27T18:00:01Z" } }] }""")]
  public void AFileThatMakesNoSense_IsRefused(string text)
  {
    System.IO.File.WriteAllText(File, text);

    Assert.Contains(File, Assert.Throws<SettingsException>(() => Settings.Load(File)).Message, StringComparison.Ordinal);
    Assert.Equal(text, System.IO.File.ReadAllText(File));
  }

  /// <summary>From when everything came from Family Link. Ignoring what is not known any more would drop the rules without a word.</summary>
  [Theory]
  [InlineData("\"followedDevice\": { \"id\": \"1\", \"name\": \"Phone\" }")]
  [InlineData("\"enforce\": { \"bedtime\": true }")]
  public void AFileFromAnOlderVersion_IsRefused_AndSaysWhatToDo(string old)
  {
    System.IO.File.WriteAllText(File, $$"""{ "assignments": [{ "account": { "id": "1", "name": "kid" }, {{old}} }] }""");

    var problem = Assert.Throws<SettingsException>(() => Settings.Load(File)).Message;

    Assert.Contains(File, problem, StringComparison.Ordinal);
    Assert.Contains("Delete this file, and set everything up again.", problem, StringComparison.Ordinal);
  }

  /// <summary>A name that is not known is a typing mistake, and no reason to start over.</summary>
  [Fact]
  public void AnUnknownName_IsNamed()
  {
    System.IO.File.WriteAllText(File, """{ "assignments": [{ "account": { "id": "1", "name": "kid" }, "bedtimes": {} }] }""");

    Assert.Contains("'bedtimes'", Assert.Throws<SettingsException>(() => Settings.Load(File)).Message, StringComparison.Ordinal);
  }

  /// <summary>Bonus time can only be given in Family Link, but it stays when an account stops following a device.</summary>
  [Fact]
  public void EveryKindOfLockOrUnlock_CanBeKept()
  {
    foreach (var action in new ParentAction[] { new ParentAction.Lock(Samples.At(18)), new ParentAction.Unlock(Samples.At(18)), new ParentAction.Bonus(Samples.At(18), TimeSpan.FromMinutes(30)) })
    {
      var kid = RuleChanges.StopFollowing(Samples.AnasPhone, new() { Action = action }, _ => false);
      new Settings { Assignments = [kid] }.Save(File);

      Assert.Equal(action, Assert.Single(Settings.Load(File).Assignments).ParentAction);
    }
  }

  /// <summary>A new account restricts nothing, and asks for nothing that only Family Link has.</summary>
  [Fact]
  public void ANewAccount_HasThePCAsTheSourceOfEverything()
  {
    var added = new Assignment(Samples.AnasPhone.Account);

    Assert.All(Enum.GetValues<RuleKind>(), r => Assert.Equal((Source.Pc, WeekText.None), (added.SourceOf(r), added.OnPc(r))));
    Assert.Equal((false, false, false), (added.Enabled, added.TakesFromFamilyLink, added.HasRules));
    Assert.True(Samples.OnPc.HasRules);
    new Settings { Assignments = [added] }.Save(File);
    Assert.Equal([added], Settings.Load(File).Assignments);
  }

  [Fact]
  public void AGracePeriod_CanBeUnlimited()
  {
    System.IO.File.WriteAllText(File, """{ "gracePeriod": { "offlineHours": null } }""");

    Assert.Equal(new(null, TimeSpan.FromHours(24)), Settings.Load(File).GracePeriod.ToPeriods());
  }

  [Theory]
  [InlineData(0, true)]
  [InlineData(60, true)]
  [InlineData(61, false)]
  [InlineData(-1, false)]
  public void TheTimeForTheReaderToStart_IsLimited(int minutes, bool isAllowed)
  {
    System.IO.File.WriteAllText(File, $$"""{ "gracePeriod": { "readerStartMinutes": {{minutes}} } }""");

    Assert.Equal(2, new Settings().GracePeriod.ReaderStartMinutes);
    if (isAllowed)
    {
      Assert.Equal(minutes, Settings.Load(File).GracePeriod.ReaderStartMinutes);
    }
    else
    {
      Assert.Contains("readerStartMinutes", Assert.Throws<SettingsException>(() => Settings.Load(File)).Message, StringComparison.Ordinal);
    }
  }

  /// <summary>Otherwise it would be up to chance which of the two rules apply.</summary>
  [Fact]
  public void AnAccount_CanOnlyBeSetUpOnce() =>
    Assert.Throws<SettingsException>(() => new Settings { UseFamilyLink = true, Assignments = [Samples.AnasPhone, Samples.OnPc] }.Save(File));

  private static readonly Named Parent = new("S-1-5-21-1-1-1-1000", "parent");

  /// <summary>A file from before the parent's app existed.</summary>
  [Fact]
  public void WithoutParents_NobodyHasDecidedAboutThem()
  {
    System.IO.File.WriteAllText(File, """{ "timeZone": "Europe/Zagreb" }""");

    Assert.Null(Settings.Load(File).Parents);
  }

  [Fact]
  public void TheParentsApp_CanBeGivenAndTakenAway()
  {
    var settings = new Settings { UseFamilyLink = true, Assignments = [Samples.AnasPhone] }.SetParent(Parent, true).SetParent(Parent with { Id = Parent.Id.ToLowerInvariant() }, true);
    settings.Save(File);

    Assert.Equal(Parent.Name, Assert.Single(Settings.Load(File).Parents!).Name);
    // Nobody is different from not decided yet, as the next installation would add somebody.
    Assert.Empty(settings.SetParent(Parent, false).Parents!);
  }

  /// <summary>The app names the family, and a child would see all of it.</summary>
  [Fact]
  public void AnAccountOfAChild_NeverGetsTheParentsApp()
  {
    var settings = new Settings { UseFamilyLink = true, Assignments = [Samples.AnasPhone] };

    Assert.Empty(settings.SetParent(Samples.AnasPhone.Account, true).Parents!);
    Assert.Empty(new Settings().SetParent(Samples.AnasPhone.Account, true).Add(Samples.AnasPhone).Parents!);
    Assert.Contains("belongs to a child", Assert.Throws<SettingsException>(() => (settings with { Parents = [Samples.AnasPhone.Account] }).Save(File)).Message, StringComparison.Ordinal);
    Assert.Contains("more than once", Assert.Throws<SettingsException>(() => (settings with { Parents = [Parent, Parent] }).Save(File)).Message, StringComparison.Ordinal);
  }

  /// <summary>A window can be open for hours, and must not bring back what was there before.</summary>
  [Fact]
  public void AChange_KeepsWhatSomebodyElseHasChanged()
  {
    new Settings { UseFamilyLink = true, Assignments = [Samples.AnasPhone, Samples.IvosPhone] }.Save(File);
    var seen = Settings.Load(File);
    Settings.Change(File, s => s with { ReadEveryMinutes = 9 });
    Settings.Change(File, s => s.With(Samples.IvosPhone.Account.Id, a => a with { Enabled = true }));

    var changed = Settings.Change(File, s => s.With(seen.Assignments[0].Account.Id, a => a with { Enabled = true }));

    Assert.Equal((9, true, true), (changed.ReadEveryMinutes, changed.Assignments[0].Enabled, changed.Assignments[1].Enabled));
    Assert.Equal(changed.Assignments, Settings.Load(File).Assignments);
    // It can also be gone by now.
    Settings.Change(File, s => s.Remove(Samples.AnasPhone.Account.Id));
    Assert.Equal("ivo", Assert.Single(Settings.Change(File, s => s.With(Samples.AnasPhone.Account.Id, a => a with { Enabled = true })).Assignments).Account.Name);
  }

  [Fact]
  public void AChangeThatMakesNoSense_IsNotSaved()
  {
    new Settings { ReadEveryMinutes = 9 }.Save(File);

    Assert.Throws<SettingsException>(() => Settings.Change(File, s => s with { ReadEveryMinutes = 0 }));

    Assert.Equal(9, Settings.Load(File).ReadEveryMinutes);
  }

  /// <summary>Two browsers cannot share a sign-in, so --setup has to wait until the dry run has ended.</summary>
  [Fact]
  public void TheDirectory_IsOnlyUsedByOneProgramAtATime()
  {
    using (DataDirectory.Open(_directory))
    {
      Assert.Contains("already running", Assert.Throws<SettingsException>(() => DataDirectory.Open(_directory)).Message, StringComparison.Ordinal);
    }
    DataDirectory.Open(_directory).Dispose();
  }

  [Fact]
  public void EachBrowser_HasASignInOfItsOwn()
  {
    using var data = DataDirectory.Open(_directory);

    Assert.NotEqual(data.BrowserProfile(BrowserKind.Edge), data.BrowserProfile(BrowserKind.Chrome));
  }
}
