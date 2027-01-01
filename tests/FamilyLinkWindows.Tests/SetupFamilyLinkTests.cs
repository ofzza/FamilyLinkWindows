using FamilyLink.Core;
using FamilyLink.Reader;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>Signing in to Google, following a device, and ending that.</summary>
public sealed class SetupFamilyLinkTests : SetupRun
{
  private static readonly FamilyLinkException Expired = new(ReadProblem.SignedOut, "The Google sign-in has expired.");

  /// <summary>Different from what is set on the PC. School time is off, and a parent has locked the device.</summary>
  private static readonly ScreenTimeRules Last = new()
  {
    BedtimeOn = true,
    Windows = [.. Week<int>.AllDays.Select(d => new WeeklyWindow(ScheduleKind.Bedtime, d, new(20, 0), new(6, 0)))],
    DailyLimits = new Dictionary<DayOfWeek, int> { [DayOfWeek.Friday] = 90 },
  };

  private static readonly Followed Tablet = new(new("child-ana", "Ana"), new("ana-tablet", "Tablet 2"));

  /// <summary>An account with rules of its own, and a device that could be asked for others.</summary>
  private static Settings Following(Func<Assignment, Assignment>? change = null) => WithKid(a => (change ?? (b => b))(a with { Follows = AnasPhone.Follows })) with { UseFamilyLink = true };

  /// <summary>From an account without Google to one that takes everything from there, in one go.</summary>
  [Fact]
  public async Task FollowingADevice_LeadsThroughTheSignIn_AndAsksWhatToUse()
  {
    Reader.Rules["ana-tablet"] = Last with { Action = new ParentAction.Lock(At(12)) };

    await Run(WithKid(), "#Change kid", "#Follow a device", "", "#Ana", "#Tablet 2", "y", "0", "0");

    Assert.Equal([false], Reader.SignIns);
    Assert.True(Saved!.UseFamilyLink);
    Assert.Equal(RuleChanges.Follow(OnPc, Tablet, usesEverything: true), SavedKid);
    Assert.Contains("bedtime, school time, the daily limit, and your locks, unlocks and bonus time there", Output, StringComparison.Ordinal);
    Assert.Contains("18:00  kid follows Tablet 2: would lock: locked by a parent", Output, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("")]
  [InlineData("n")]
  public async Task WithoutAYes_NothingElseChanges(string answer)
  {
    await Run(WithKid(), "#Change kid", "#Follow a device", "", "#Ana", "#Tablet 2", answer, "0", "0");

    Assert.Equal(OnPc with { Follows = Tablet }, SavedKid);
    Assert.Contains("18:00  kid follows Tablet 2: allowed until 21:30, then bedtime until 07:00.", Output, StringComparison.Ordinal);
  }

  /// <summary>It was asked when the first one was chosen.</summary>
  [Fact]
  public async Task AnotherDevice_KeepsTheSources_AndEverythingElse()
  {
    await Run(new FakeInstalled(this), WithAnasPhone with { Assignments = [AnasPhone with { Enabled = true }] }, "#Change kid", "#another device", "#Ana", "#Tablet 2", "0", "0");

    Assert.Equal(AnasPhone with { Enabled = true, Follows = Tablet }, SavedKid);
    Assert.DoesNotContain("Use everything", Output, StringComparison.Ordinal);
    Assert.Equal((1, 7), (ChangesForReader, Saved!.ReadEveryMinutes));
  }

  /// <summary>Two children can have almost the same name.</summary>
  [Fact]
  public async Task ChildrenWithSimilarNames_AreToldApartByTheirAddress()
  {
    Reader.Children = [FakeReader.Ana with { Email = "ana@example.com" }, FakeReader.Ivo];

    await Run(Following(), "#Change kid", "#another device", "0", "0", "0");

    Assert.Contains("  1  Ana (ana@example.com)", Output, StringComparison.Ordinal);
    Assert.Contains("  2  Ivo" + Environment.NewLine, Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AChildWithoutDevices_CannotBeFollowed()
  {
    Reader.Children = [FakeReader.Ana with { Devices = [] }];

    await Run(Following(), "#Change kid", "#another device", "#Ana", "0", "0");

    Assert.Contains("Ana has no device in Family Link", Output, StringComparison.Ordinal);
    Assert.Null(Saved);
  }

  /// <summary>The choice is right, and Google may only be busy.</summary>
  [Fact]
  public async Task WhenTheRulesCannotBeRead_TheChoiceIsStillSaved()
  {
    Reader.Problem = new(ReadProblem.Unreachable, "Family Link does not answer.");
    Reader.ProblemOnlyFor = "child-ana";

    await Run(WithKid(), "#Change kid", "#Follow a device", "", "#Ana", "#Tablet 2", "y", "0", "0");

    Assert.Equal(Tablet, SavedKid.Follows);
    Assert.Contains("as it was never read. Family Link does not answer.", Output, StringComparison.Ordinal);
  }

  /// <summary>That is why many a parent uses --setup, so nobody should have to look for it.</summary>
  [Fact]
  public async Task AnExpiredSignIn_IsTheFirstThingThatIsAsked()
  {
    Reader.Problem = Expired;
    Reader.OnSignIn = () => Reader.Problem = null;

    Assert.True(await Run(WithAnasPhone, "", "0"));

    Assert.Equal([false], Reader.SignIns);
    Assert.Equal(AnasPhone, Assert.Single(Current.Assignments));
  }

  /// <summary>Closing the window too early happens easily.</summary>
  [Fact]
  public async Task ASignInThatDidNotWork_CanBeRepeated()
  {
    Reader.Problem = Expired;

    await Run(WithAnasPhone, "y", "y", "n", "0");

    Assert.Equal([false, false], Reader.SignIns);
    // Somebody follows a device, so a parent still has to be told about it.
    Assert.True(Current.UseFamilyLink);
  }

  /// <summary>Otherwise the hidden browser would go on trying every minute, for nobody.</summary>
  [Fact]
  public async Task GivingUpTheFirstSignIn_LeavesFamilyLinkUnused()
  {
    Reader.Problem = Expired;

    await Run(new FakeInstalled(this), WithKid(), "#Family Link", "#Sign in to Google", "", "n", "0");

    Assert.False(Current.UseFamilyLink);
    Assert.Equal(1, ChangesForReader);
    Assert.Contains("Family Link is not used.", Output, StringComparison.Ordinal);
  }

  /// <summary>Over SSH, for example.</summary>
  [Fact]
  public async Task WhereNoWindowCanBeOpened_ItSaysToSignInAtThePC_AndEverythingElseWorks()
  {
    Reader.Problem = Expired;

    Assert.True(await Run(WithAnasPhone, null, canOpenWindow: false, "#Change kid", "#Bedtime", "#Switch it off", "0", "0"));

    Assert.Contains("Run --setup at the PC itself.", Output, StringComparison.Ordinal);
    Assert.Empty(Reader.SignIns);
    Assert.Equal(Source.Off, SavedKid.SourceOf(RuleKind.Bedtime));
  }

  /// <summary>Signing in again would not help, and the parent may have come to give extra time just because of it.</summary>
  [Theory]
  [InlineData(ReadProblem.Unreachable)]
  [InlineData(ReadProblem.NotUnderstood)]
  [InlineData(ReadProblem.BrowserFailed)]
  [InlineData(ReadProblem.SignedOut)]
  public async Task WhenFamilyLinkCannotBeRead_WhatConcernsThePC_CanStillBeChanged(ReadProblem problem)
  {
    Reader.Problem = new(problem, "Something is wrong.");
    var installed = new FakeInstalled(this) { GraceEnd = At(17), State = _ => FakeInstalled.Locked };
    string[] noSignIn = problem == ReadProblem.SignedOut ? ["n"] : [];

    Assert.True(await Run(installed, WithAnasPhone, [.. noSignIn, "#for longer", "2h", "y", "#Change kid", "#Enable", "y", "#extra time", "1h", "y", "0", "0"]));

    Assert.Contains("Something is wrong.", Output, StringComparison.Ordinal);
    Assert.Equal((At(20), true, new(At(18), At(19))), (Saved!.GracePeriod.ExtendedUntil, SavedKid.Enabled, SavedKid.ExtraTime));
    Assert.Equal(0, ChangesForReader);
    Assert.Empty(Reader.SignIns);
  }

  /// <summary>Following somebody else is the one thing that needs it, so that says why it does not work.</summary>
  [Fact]
  public async Task WithoutABrowser_OnlyFollowingDoesNotWork()
  {
    Reader.Problem = new(ReadProblem.BrowserFailed, "Edge is not installed.");

    await Run(new FakeInstalled(this), WithAnasPhone, "#Change kid", "#another device", "0", "0");

    Assert.Equal(2, Output.Split("Edge is not installed.").Length - 1);
    Assert.Null(Saved);
  }

  [Fact]
  public async Task AGoogleAccountWithoutChildren_CanBeReplacedByAnother()
  {
    Reader.Children = [];
    Reader.OnSignIn = () => Reader.Children = [FakeReader.Ivo];

    await Run(Following(), "y", "#Change kid", "#another device", "#Ivo", "1", "n", "0", "0");

    Assert.Equal([true], Reader.SignIns);
    Assert.Equal("Ivo", SavedKid.Follows!.Child.Name);
  }

  [Fact]
  public async Task AnotherGoogleAccount_StartsOver()
  {
    Reader.OnSignIn = () => Reader.Children = [FakeReader.Ivo];

    await Run(WithAnasPhone, "#Family Link", "#again", "y", "#Change kid", "#another device", "0", "0", "0");

    Assert.Equal([true], Reader.SignIns);
    Assert.DoesNotContain("  2  Ivo", Output, StringComparison.Ordinal);
    Assert.Contains("  1  Ivo", Output, StringComparison.Ordinal);
  }

  /// <summary>Each browser has a sign-in of its own. Before the first one, there is nothing to read with it.</summary>
  [Fact]
  public async Task AnotherBrowser_IsUsedFromThenOn()
  {
    await Run(WithAnasPhone, "#Family Link", "#Use Chrome instead of Edge", "0");
    Assert.Equal((BrowserKind.Chrome, BrowserKind.Chrome, 2), (Saved!.Browser, OpenedWith!.Browser, Opened));

    await Run(WithKid(), "#Family Link", "#Use Chrome", "0");
    Assert.Equal((BrowserKind.Chrome, 0), (Saved!.Browser, Opened));
  }

  /// <summary>What Family Link says is shown, as a parent wants to know it before changing anything.</summary>
  [Fact]
  public async Task WhereEachRuleComesFrom_IsShown()
  {
    var installed = new FakeInstalled(this) { Last = Last };

    await Run(installed, Following(a => a.WithSource(RuleKind.Bedtime, Source.FamilyLink).WithSource(RuleKind.SchoolTime, Source.FamilyLink)), "#Change kid", "0", "0");

    Assert.Contains("  Bedtime: from Family Link: daily 20:00-06:00", Output, StringComparison.Ordinal);
    Assert.Contains("  School time: from Family Link, where it is off", Output, StringComparison.Ordinal);
    Assert.Contains("  Daily limit: daily 2h", Output, StringComparison.Ordinal);
    Assert.Contains("  Follows Phone 1 of Ana in Family Link. Locks, unlocks and bonus time from there do not count", Output, StringComparison.Ordinal);
    Assert.Contains("  Now: allowed until 20:00, then bedtime until 06:00.", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task OneRule_CanComeFromFamilyLink_AndGoBack()
  {
    var installed = new FakeInstalled(this) { Last = Last };

    await Run(installed, Following(), "#Change kid", "#Bedtime", "#Take it from Family Link", "#Use locks, unlocks and bonus time", "0", "0");
    Assert.Equal((Source.FamilyLink, "daily 21:30-07:00", Source.Pc, true), (SavedKid.SourceOf(RuleKind.Bedtime), SavedKid.OnPc(RuleKind.Bedtime), SavedKid.SourceOf(RuleKind.DailyLimit), SavedKid.FamilyLinkActions));
    // The reader knows the device already.
    Assert.Equal(0, ChangesForReader);

    var taken = Saved!;
    await Run(installed, taken, "#Change kid", "#Bedtime", "#Set it on this PC instead", "", "#Ignore locks", "0", "0");
    Assert.Equal((Source.Pc, "daily 20:00-06:00", false), (SavedKid.SourceOf(RuleKind.Bedtime), SavedKid.OnPc(RuleKind.Bedtime), SavedKid.FamilyLinkActions));
    Assert.Contains("  On this PC: daily 21:30-07:00", Output, StringComparison.Ordinal);
    Assert.Contains("  In Family Link: daily 20:00-06:00", Output, StringComparison.Ordinal);

    await Run(installed, taken, "#Change kid", "#Bedtime", "#Set it on this PC instead", "n", "0", "0");
    Assert.Equal((Source.Pc, "daily 21:30-07:00"), (SavedKid.SourceOf(RuleKind.Bedtime), SavedKid.OnPc(RuleKind.Bedtime)));
  }

  /// <summary>A parent who says "on this PC" means that it applies, also when Family Link has it switched off.</summary>
  [Fact]
  public async Task ARuleThatIsSetOnThePC_IsOn()
  {
    var installed = new FakeInstalled(this) { Last = Last with { BedtimeOn = false } };

    await Run(installed, Following(a => a.WithSource(RuleKind.Bedtime, Source.FamilyLink).WithOnPc(RuleKind.Bedtime, "none")), "#Change kid", "#Bedtime", "#Set it on this PC", "0", "0");

    Assert.Equal((Source.Pc, "daily 20:00-06:00"), (SavedKid.SourceOf(RuleKind.Bedtime), SavedKid.OnPc(RuleKind.Bedtime)));
    Assert.Contains("Bedtime is set on this PC now: daily 20:00-06:00.", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AnAccount_CanStopFollowing_AndTheSignInStays()
  {
    var installed = new FakeInstalled(this) { Last = Last with { Action = new ParentAction.Lock(At(12)) } };

    await Run(installed, WithAnasPhone, "#Change kid", "#Stop following", "", "0", "0");
    Assert.Null(Saved);

    await Run(installed, WithAnasPhone, "#Change kid", "#Stop following", "y", "0", "0");
    Assert.Equal(RuleChanges.StopFollowing(AnasPhone, installed.Last, _ => false), SavedKid);
    Assert.Equal(new ParentAction.Lock(At(12)), SavedKid.ParentAction);
    Assert.Equal((true, 1, 0), (Saved!.UseFamilyLink, ChangesForReader, SignOuts));
  }

  [Fact]
  public async Task UsingFamilyLink_CanBeEnded_WithOneChoice()
  {
    var installed = new FakeInstalled(this) { Last = Last };
    var settings = WithAnasPhone with { Assignments = [AnasPhone.WithOnPc(RuleKind.Bedtime, "daily 21:30-07:00")] };

    await Run(installed, settings, "#Family Link", "#Stop using", "n", "", "0");
    Assert.Equal((null, 0), (Saved, SignOuts));

    // Keeps the bedtime that was set on the PC before.
    await Run(installed, settings, "#Family Link", "#Stop using", "n", "y", "0");
    Assert.Equal((false, 1), (Saved!.UseFamilyLink, SignOuts));
    Assert.Equal(("daily 21:30-07:00", "fri 1h 30m", null), (SavedKid.OnPc(RuleKind.Bedtime), SavedKid.OnPc(RuleKind.DailyLimit), SavedKid.Follows));
    Assert.Contains("the Google sign-in is deleted", Output, StringComparison.Ordinal);
    Assert.Contains("Family Link, which is not used", Output, StringComparison.Ordinal);
  }

  /// <summary>The rules must be safe on the PC before anything is deleted, and a parent has to know what is left.</summary>
  [Fact]
  public async Task ASignInThatCannotBeDeleted_IsReported()
  {
    OnSignOut = () =>
    {
      Assert.False(Current.UseFamilyLink);
      throw new SettingsException("The Google sign-in could not be deleted: it is in use.");
    };

    await Run(new FakeInstalled(this), WithAnasPhone, "#Family Link", "#Stop using", "y", "0");

    Assert.Contains("it is in use.", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("the Google sign-in is deleted", Output, StringComparison.Ordinal);
    // It was never read, so a parent has to know that nothing is taken over.
    Assert.Contains("Nobody knows what Family Link says for kid", Output, StringComparison.Ordinal);
  }

  /// <summary>By hand, there may be no file with what was read last.</summary>
  [Fact]
  public async Task ByHand_TheLastHoursAreReadOnceMore()
  {
    Reader.Rules["ana-phone"] = Last;

    await Run(WithAnasPhone, "#Change kid", "#Stop following", "y", "0", "0");

    Assert.Equal("daily 20:00-06:00", SavedKid.OnPc(RuleKind.Bedtime));
  }
}
