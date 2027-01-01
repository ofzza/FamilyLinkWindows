using FamilyLinkWindows.Messages;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>Adding an account without Google, and what applies to every account.</summary>
public sealed class SetupTests : SetupRun
{
  /// <summary>The whole way without Family Link: nothing may open a browser, or ask for Google.</summary>
  [Fact]
  public async Task WithoutGoogle_AnAccountGetsItsRules()
  {
    Assert.True(await Run(new Settings(), "", "#kid", "#Bedtime", "mon-fri 21:00-07:00, sat-sun 22:30-08:00", "#School time", "mon-fri 8-13", "#Daily limit", "daily 2h", "0", "0"));

    var expected = new Assignment(AnasPhone.Account).WithOnPc(RuleKind.Bedtime, "mon-fri 21:00-07:00, sat-sun 22:30-08:00").WithOnPc(RuleKind.SchoolTime, "mon-fri 08:00-13:00").WithOnPc(RuleKind.DailyLimit, "daily 2h");
    Assert.Equal([expected], Saved!.Assignments);
    Assert.Equal((Zagreb.Id, false, 0), (Saved.TimeZone, Saved.UseFamilyLink, Opened));
    Assert.Contains("  1  kid (Ana Example)", Output, StringComparison.Ordinal);
    Assert.Contains("kid is added. Nothing is restricted yet.", Output, StringComparison.Ordinal);
    Assert.Contains("  Bedtime: nothing is set", Output, StringComparison.Ordinal);
    Assert.Contains("  Bedtime: mon-fri 21:00-07:00, sat-sun 22:30-08:00", Output, StringComparison.Ordinal);
    Assert.Contains("  Now: allowed until 21:00, then bedtime until 07:00. Daily limit of 120 minutes, which only the installed program applies.", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("Reading Family Link", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AnAdministrator_IsOnlyUsedAfterAWarning()
  {
    Assert.False(await Run(Empty, "#parent", "", "0"));
    Assert.Null(Saved);
    Assert.Contains("Warning: parent is an administrator", Output, StringComparison.Ordinal);

    Assert.True(await Run(Empty, "#parent", "y", "0", "0"));
    Assert.Equal("parent", SavedKid.Account.Name);
  }

  [Fact]
  public async Task AStandardAccount_GetsNoWarning()
  {
    await Run(Empty, "#kid", "0", "0");

    Assert.DoesNotContain("Warning", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AnAccount_IsOnlyRemovedAfterAYes()
  {
    Assert.True(await Run(WithKid(), "#Change kid", "#Remove kid", "", "0", "0"));
    Assert.Null(Saved);

    Assert.False(await Run(WithKid(), "#Change kid", "#Remove kid", "y", "0"));
    Assert.Empty(Saved!.Assignments);
    Assert.Contains("No Windows account is set up.", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AnAccountThatIsSetUp_IsNotOfferedAgain()
  {
    await Run(WithKid(), "#Add", "0", "0");

    Assert.DoesNotContain("  1  kid", Output, StringComparison.Ordinal);
    Assert.Contains("  1  parent, an administrator", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AWrongAnswer_IsAskedAgain()
  {
    Assert.True(await Run(Empty, "", "kid", "-1", "9", "1", "0", "0"));
    Assert.Equal(4, Output.Split("Enter a number from 0 to 2.").Length - 1);
  }

  /// <summary>Ctrl+Z, or a terminal that is closed.</summary>
  [Fact]
  public async Task WhenTheInputEnds_WhatWasSavedStays()
  {
    Assert.True(await Run(Empty, "#kid", "#Bedtime", "daily 21:00-07:00"));
    Assert.Equal("daily 21:00-07:00", SavedKid.OnPc(RuleKind.Bedtime));
    Assert.False(await Run(Empty));
  }

  [Fact]
  public async Task TheTimeZone_IsAskedFirst_AndOnlyOnce()
  {
    Assert.True(await Run(WithKid() with { TimeZone = null }, "", "0"));

    Assert.Equal(Zagreb.Id, Saved!.TimeZone);
    Assert.Single(Saved.Assignments);
    Assert.Contains($"Windows uses {Zagreb.DisplayName} now.", Output, StringComparison.Ordinal);

    await Run(Saved, "0");
    Assert.DoesNotContain("Is that right?", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AnotherTimeZone_IsFoundByACity()
  {
    Assert.True(await Run(WithKid() with { TimeZone = null }, "n", "", "somewhere", "nowhere", "tokyo", "1", "0"));

    Assert.Equal("Asia/Tokyo", Saved!.TimeZone);
    Assert.Contains("No time zone has that in its name.", Output, StringComparison.Ordinal);
    Assert.Equal(2, Output.Split("Too many time zones").Length - 1);
  }

  /// <summary>The rules from Family Link were read for the old one. Without it, the reader has nothing to do with that.</summary>
  [Theory]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  public async Task TheTimeZone_CanBeChangedLater(bool usesFamilyLink, int restarts)
  {
    Assert.True(await Run(new FakeInstalled(this), usesFamilyLink ? WithAnasPhone : WithKid(), "#every account", "#Time zone", "n", "tokyo", "0", "n", "tokyo", "1"));

    Assert.Equal(("Asia/Tokyo", restarts), (Saved!.TimeZone, ChangesForReader));
    Assert.Contains($"Time zone: {Zagreb.DisplayName}", Output, StringComparison.Ordinal);
  }

  /// <summary>Neither a new account nor an update may start to lock by itself.</summary>
  [Fact]
  public async Task ANewAccount_IsOnlyEnabledAfterAYes()
  {
    await Run(new FakeInstalled(this) { HasRunBefore = false }, Empty, "#kid", "#Bedtime", "daily 21:00-07:00", "0", "", "0");
    Assert.False(SavedKid.Enabled);
    Assert.Contains("With the screen time rules enabled, kid only gets to the sign-in screen", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("urgent notifications", Output, StringComparison.Ordinal);

    await Run(new FakeInstalled(this) { HasRunBefore = false }, Empty, "#kid", "#Bedtime", "daily 21:00-07:00", "0", "y", "0");
    Assert.True(SavedKid.Enabled);
    Assert.Contains("kid: the screen time rules are enabled", Output, StringComparison.Ordinal);
    Assert.Contains("Now sign in as kid once. When Windows asks whether \"Screen time\" may send urgent notifications, allow it", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("right now", Output, StringComparison.Ordinal);

    // Also when it was set up here before, and then removed.
    await Run(new FakeInstalled(this), Empty, "#kid", "#Bedtime", "daily 21:00-07:00", "0", "", "0");
    Assert.False(SavedKid.Enabled);
  }

  /// <summary>There is nothing to enable yet.</summary>
  [Fact]
  public async Task ANewAccountWithoutRules_LeadsToNoQuestion()
  {
    await Run(new FakeInstalled(this), Empty, "#kid", "0", "0");

    Assert.DoesNotContain("[y/N]", Output, StringComparison.Ordinal);
  }

  /// <summary>Otherwise the only administrator of a PC could be locked out.</summary>
  [Fact]
  public async Task WhoeverRunsSetup_CannotBeLocked()
  {
    await Run(new FakeInstalled(this), Empty, "#parent", "y", "#Bedtime", "daily 21:00-07:00", "#Enable", "0", "0");

    Assert.False(SavedKid.Enabled);
    Assert.Contains("You are using parent yourself, so the rules cannot be enabled for it.", Output, StringComparison.Ordinal);

    // Another parent can have enabled them.
    await Run(new FakeInstalled(this), Empty with { Assignments = [OnPc with { Account = new("S-1-5-21-1-1-1-1000", "parent"), Enabled = true }] }, "#Change parent", "0", "0");
    Assert.DoesNotContain("Lock parent", Output, StringComparison.Ordinal);
    Assert.Contains("Disable the screen time rules for parent", Output, StringComparison.Ordinal);
  }

  /// <summary>Everything that the parent's app can change, with the same words when it is refused.</summary>
  [Fact]
  public async Task WhatAppliesToEveryAccount_CanBeChanged()
  {
    await Run(new FakeInstalled(this), WithKid(), "#every account",
      "#When a day begins", "late", "4:30", "#cannot be reached", "none", "#a parent is needed", "x", "48", "#is warned", "10 5", "#stops counting", "", "0", "0");

    Assert.Equal((new(4, 30), null, 48), (Saved!.DayBegins, Saved.GracePeriod.OfflineHours, Saved.GracePeriod.NeedsParentHours));
    Assert.Equal([10, 5], Saved.Timing.WarnMinutesBefore);
    Assert.Equal(5, Saved.Timing.PauseAfterMinutes);
    Assert.Equal((0, 7), (ChangesForReader, Saved.ReadEveryMinutes));
    Assert.Contains("The time at which a day begins has to be such as 06:00.", Output, StringComparison.Ordinal);
    Assert.Contains("The hours while a parent is needed have to be a whole number from 0 to 8760, or none for unlimited.", Output, StringComparison.Ordinal);
    Assert.Contains("cannot be reached: none", Output, StringComparison.Ordinal);
  }

  /// <summary>Nothing is locked then, so nobody is warned, and no time is counted.</summary>
  [Fact]
  public async Task ByHand_OnlyWhatIsShownCanBeChanged()
  {
    await Run(WithKid(), "#Change kid", "0", "#every account", "0", "0");

    foreach (var text in new[] { "the screen time rules", "extra time", "Lock kid", "is warned", "stops counting", "the parent's app", "for longer" })
    {
      Assert.DoesNotContain(text, Output, StringComparison.OrdinalIgnoreCase);
    }
    Assert.Contains("When a day begins", Output, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(20, "15m", 20, 15)]
  [InlineData(20, "", 44, 0)]
  // It has ended already, so it counts from now.
  [InlineData(17, "1h 30m", 19, 30)]
  public async Task KeepingTheRulesLonger_CountsFromTheEnd_OrFromNow(int end, string answer, int hour, int minute)
  {
    var installed = new FakeInstalled(this) { GraceEnd = At(end) };

    await Run(installed, WithAnasPhone, "#for longer", "soon", answer, "", "0");

    Assert.Equal(At(0).AddHours(hour).AddMinutes(minute), Saved!.GracePeriod.ExtendedUntil);
    Assert.Equal(0, ChangesForReader);
    Assert.Contains("Enter minutes, hours or both, up to 8760 hours.", Output, StringComparison.Ordinal);

    await Run(installed, WithAnasPhone, "#for longer", "15m", "n", "0");
    Assert.Null(Saved);
  }

  [Fact]
  public async Task KeepingTheRulesLonger_IsOnlyOfferedDuringOrAfterAGracePeriod()
  {
    await Run(new FakeInstalled(this), WithAnasPhone, "0");

    Assert.DoesNotContain("Keep the last known rules", Output, StringComparison.Ordinal);
  }

  /// <summary>The other accounts than those of children. Choosing one changes it.</summary>
  [Fact]
  public async Task AParent_ChoosesWhoGetsTheParentsApp()
  {
    await Run(new FakeInstalled(this), WithKid(), "#every account", "#the parent's app", "1", "0", "0", "0");
    Assert.Equal("parent", Assert.Single(Saved!.Parents!).Name);
    Assert.Contains("  1  parent, an administrator: does not get it", Output, StringComparison.Ordinal);
    Assert.Contains("  1  parent, an administrator: gets it", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("kid (Ana Example): does not get it", Output, StringComparison.Ordinal);

    await Run(new FakeInstalled(this), Saved, "#every account", "#the parent's app", "1", "0", "0", "0");
    Assert.Empty(Saved!.Parents!);
  }

  /// <summary>The app names the family, and a child would see all of it.</summary>
  [Fact]
  public async Task AParentWhoBecomesAChild_LosesTheParentsApp()
  {
    await Run(new FakeInstalled(this), Empty with { Parents = [AnasPhone.Account] }, "#kid", "0", "0");

    Assert.Empty(Saved!.Parents!);
    Assert.Contains("kid does not get the parent's app any more", Output, StringComparison.Ordinal);
  }

  /// <summary>The parent's app can change something while a menu is open.</summary>
  [Fact]
  public async Task WhatSomethingElseHasChanged_Stays()
  {
    var installed = new FakeInstalled(this);
    installed.State = _ =>
    {
      Current = Current with { ReadEveryMinutes = 33 };
      return FakeInstalled.Free;
    };

    await Run(installed, WithKid(), "#Change kid", "#Enable", "0", "0");

    Assert.Equal((true, 33), (SavedKid.Enabled, Saved!.ReadEveryMinutes));
  }
}
