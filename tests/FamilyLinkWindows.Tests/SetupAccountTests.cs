using FamilyLink.Core;
using FamilyLinkWindows.Messages;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>The menu of one account that takes nothing from Family Link: its rules, locks and extra time.</summary>
public sealed class SetupAccountTests : SetupRun
{
  [Theory]
  [InlineData(new[] { 15, 5, 1 }, "kid is warned 15, 5 and 1 minutes before")]
  [InlineData(new[] { 1, 10 }, "kid is warned 10 and 1 minutes before")]
  [InlineData(new[] { 1 }, "kid is warned 1 minute before")]
  [InlineData(new int[0], "kid is not warned before")]
  public async Task TheFirstTimeTheRulesAreEnabled_ItSaysWhenTheChildIsWarned(int[] times, string expected)
  {
    await Run(new FakeInstalled(this) { HasRunBefore = false }, WithKid() with { Timing = new() { WarnMinutesBefore = times } }, "#Change kid", "#Enable", "y", "0", "0");

    Assert.Contains(expected, Output, StringComparison.Ordinal);
    Assert.True(SavedKid.Enabled);
  }

  /// <summary>A quick switch: it needs no question, and keeps everything else.</summary>
  [Fact]
  public async Task TheRules_CanBeDisabledAndEnabledAgain_WithoutAQuestion()
  {
    var enabled = Enabled(new(At(17), At(19)));

    await Run(new FakeInstalled(this), enabled, "#Change kid", "#Disable the screen time rules for kid", "0", "0");
    Assert.Equal(enabled.Assignments[0] with { Enabled = false }, SavedKid);

    await Run(new FakeInstalled(this), Saved!, "#Change kid", "#Enable the screen time rules for kid", "0", "0");
    Assert.Equal(enabled.Assignments[0], SavedKid);
    Assert.DoesNotContain("[y/N]", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("sign-in screen", Output, StringComparison.Ordinal);
    Assert.Equal(0, ChangesForReader);
  }

  [Fact]
  public async Task EnablingThatWouldLockNow_NeedsAYes()
  {
    await Run(new FakeInstalled(this) { State = _ => FakeInstalled.Locked }, WithKid(), "#Change kid", "#Enable", "", "0", "0");
    Assert.Null(Saved);
    Assert.Contains("This would lock kid right now.", Output, StringComparison.Ordinal);

    await Run(new FakeInstalled(this) { State = _ => FakeInstalled.Locked }, WithKid(), "#Change kid", "#Enable", "y", "0", "0");
    Assert.True(SavedKid.Enabled);
  }

  /// <summary>It is added to the next lock, or counts from now when it is locked already.</summary>
  [Theory]
  [InlineData(21, "15m", 21, 15)]
  [InlineData(21, "", 21, 30)]
  [InlineData(21, "24h", 45, 0)]
  [InlineData(null, "1h 30m", 19, 30)]
  public async Task ExtraTime_IsAddedToTheNextLock_OrToNow(int? locksAt, string answer, int hour, int minute)
  {
    var installed = new FakeInstalled(this) { State = a => a.ExtraTime is { } extra ? new(true, extra.Until, LockReason.Bedtime, null, null) { ExtraEnds = extra.Until } : locksAt is { } at ? new(true, At(at), LockReason.Bedtime, null, null) : FakeInstalled.Locked };
    var until = At(0).AddHours(hour).AddMinutes(minute);

    await Run(installed, Enabled(), "#Change kid", "#Give kid extra time", "soon", "24h 1m", answer, "", "0", "0");

    Assert.Equal(Enabled(new(At(18), until)).Assignments[0], SavedKid);
    Assert.Contains(locksAt is null ? "kid is locked. What you enter counts from now." : "So far, kid can use the PC until 21:00. What you enter is added to that.", Output, StringComparison.Ordinal);
    Assert.Equal(2, Output.Split("Enter minutes, hours or both, up to 24 hours. For longer, disable the screen time rules.").Length - 1);
    Assert.Contains($"Let kid use the PC until {DecisionText.Clock(until, At(18), Zagreb)}? [Y/n]", Output, StringComparison.Ordinal);

    await Run(installed, Enabled(), "#Change kid", "#Give kid extra time", "15m", "n", "0", "0");
    Assert.Null(Saved);
  }

  [Fact]
  public async Task MoreExtraTime_IsAddedToItsEnd()
  {
    var installed = new FakeInstalled(this) { State = a => new(true, a.ExtraTime!.Until, LockReason.Bedtime, null, null) { ExtraEnds = a.ExtraTime.Until } };

    await Run(installed, Enabled(new(At(17), At(22))), "#Change kid", "#Give kid more extra time", "30m", "", "#more extra time", "15m", "", "0", "0");

    Assert.Equal(new(At(18), At(22, 45)), SavedKid.ExtraTime);
  }

  [Fact]
  public async Task ExtraTime_CanBeEnded_WithAQuestionWhenThatLocks()
  {
    var given = Enabled(new(At(17), At(22)));
    ChildState Running(ChildState without, Assignment a) => a.ExtraTime is null ? without : new(true, At(22), LockReason.Bedtime, null, null) { ExtraEnds = At(22) };

    await Run(new FakeInstalled(this) { State = a => Running(FakeInstalled.Locked, a) }, given, "#Change kid", "#End the extra time of kid", "", "0", "0");
    Assert.Null(Saved);
    Assert.Contains("This locks kid right now.", Output, StringComparison.Ordinal);

    await Run(new FakeInstalled(this) { State = a => Running(FakeInstalled.Locked, a) }, given, "#Change kid", "#End the extra time", "y", "0", "0");
    Assert.Equal(Enabled().Assignments[0], SavedKid);

    await Run(new FakeInstalled(this) { State = a => Running(FakeInstalled.Free, a) }, given, "#Change kid", "#End the extra time", "0", "0");
    Assert.Equal(Enabled().Assignments[0], SavedKid);
    Assert.DoesNotContain("right now", Output, StringComparison.Ordinal);
  }

  /// <summary>There is nothing to put off then. At 18:00, a day later is the last that counts.</summary>
  [Theory]
  [InlineData(true, 18, 0, true)]
  [InlineData(true, 18, 1, false)]
  [InlineData(true, null, 0, false)]
  [InlineData(false, 18, 0, false)]
  public async Task ExtraTime_IsOnlyOfferedWhenSomethingLocksWithinADay(bool enabled, int? hour, int minute, bool expected)
  {
    var state = hour is { } h ? new ChildState(true, At(h, minute, day: 26), LockReason.Bedtime, null, null) : FakeInstalled.Free;

    await Run(new FakeInstalled(this) { State = _ => state }, enabled ? Enabled() : WithKid(), "#Change kid", "0", "0");

    Assert.Equal(expected, Output.Contains("extra time", StringComparison.Ordinal));
  }

  /// <summary>Somebody can unlock the account while the menu is open.</summary>
  [Fact]
  public async Task WhenNothingLocksAnymore_NoExtraTimeIsSaved()
  {
    var looks = 0;

    await Run(new FakeInstalled(this) { State = _ => looks++ == 0 ? FakeInstalled.Locked : FakeInstalled.Free }, Enabled(), "#Change kid", "#extra time", "0", "0");

    Assert.Null(Saved);
    Assert.Contains("Nothing locks kid within the next 24 hours anymore.", Output, StringComparison.Ordinal);
  }

  /// <summary>It is what a parent wants at once, so nothing is asked, and the reader has nothing to do with it.</summary>
  [Fact]
  public async Task AnAccount_CanBeLockedAndUnlocked()
  {
    await Run(new FakeInstalled(this), Enabled(), "#Change kid", "#Lock kid", "0", "0");
    Assert.Equal(new ParentAction.Lock(At(18)), SavedKid.ParentAction);
    Assert.Contains("  Now: locked by a parent, until a parent unlocks it.", Output, StringComparison.Ordinal);
    Assert.Contains("  4  Bedtime", Output, StringComparison.Ordinal);

    await Run(new FakeInstalled(this), Saved!, "#Change kid", "#Unlock kid", "0", "0");
    Assert.Equal(new ParentAction.Unlock(At(18)), SavedKid.ParentAction);
    Assert.Contains("  Now: allowed until the time for today is used up. 0 of 120 minutes are used today.", Output, StringComparison.Ordinal);
    Assert.Equal(0, ChangesForReader);
  }

  [Theory]
  [InlineData(true, null, true, false)]
  [InlineData(false, LockReason.Bedtime, true, true)]
  [InlineData(false, LockReason.Parent, false, true)]
  [InlineData(false, LockReason.RulesTooOld, true, false)]
  public async Task LockingAndUnlocking_AreOnlyOfferedWhenTheyHelp(bool isAllowed, LockReason? reason, bool canLock, bool canUnlock)
  {
    var installed = new FakeInstalled(this) { State = _ => new(isAllowed, null, reason, null, null) };

    await Run(installed, Enabled(), "#Change kid", "0", "0");
    Assert.Equal((canLock, canUnlock), (Output.Contains("  Lock kid", StringComparison.Ordinal), Output.Contains("  Unlock kid", StringComparison.Ordinal)));

    await Run(installed, WithKid(), "#Change kid", "0", "0");
    Assert.DoesNotContain("lock kid", Output, StringComparison.OrdinalIgnoreCase);
  }

  [Fact]
  public async Task HoursThatAreNotUnderstood_AreAskedAgain()
  {
    await Run(WithKid(), "#Change kid", "#Bedtime", "#Enter the hours", "21:00-07:00", "mon-fri 21:00-07:00, fri 22:00-07:00", "sun-thu 21:00-07:00", "0", "0");

    Assert.Equal("sun-thu 21:00-07:00", SavedKid.OnPc(RuleKind.Bedtime));
    Assert.Contains("Name the days before \"21:00-07:00\"", Output, StringComparison.Ordinal);
    Assert.Contains("Friday is named more than once.", Output, StringComparison.Ordinal);
    Assert.Contains("[daily 21:30-07:00]", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task Hours_CanBeKeptOrDeleted()
  {
    await Run(WithKid(), "#Change kid", "#Bedtime", "#Enter the hours", "", "0", "0");
    Assert.Null(Saved);

    await Run(WithKid(), "#Change kid", "#Daily limit", "#Enter the time", "none", "0", "0");
    Assert.Equal("none", SavedKid.OnPc(RuleKind.DailyLimit));
    Assert.Equal("daily 21:30-07:00", SavedKid.OnPc(RuleKind.Bedtime));
  }

  /// <summary>A parent who switches bedtime off for the holidays does not want to enter it again.</summary>
  [Fact]
  public async Task ARuleThatIsOff_KeepsItsHours()
  {
    await Run(new FakeInstalled(this), Enabled(), "#Change kid", "#Bedtime", "#Switch it off", "0", "0");
    Assert.Equal((Source.Off, "daily 21:30-07:00"), (SavedKid.SourceOf(RuleKind.Bedtime), SavedKid.OnPc(RuleKind.Bedtime)));
    Assert.Contains("  Bedtime: off, with daily 21:30-07:00 for when it is on again", Output, StringComparison.Ordinal);

    await Run(new FakeInstalled(this), Saved!, "#Change kid", "#Bedtime", "#Switch it on again, with daily 21:30-07:00", "0", "0");
    Assert.Equal(Enabled().Assignments[0], SavedKid);
  }

  /// <summary>A parent who enters the wrong hours by mistake would throw the child out.</summary>
  [Fact]
  public async Task AChangeThatLocksNow_NeedsAYes()
  {
    string[] early = ["#Change kid", "#Bedtime", "#Enter the hours", "daily 17:00-07:00"];

    await Run(new FakeInstalled(this), Enabled(), [.. early, "", "0", "0"]);
    Assert.Null(Saved);
    Assert.Contains("This locks kid right now.", Output, StringComparison.Ordinal);

    await Run(new FakeInstalled(this), Enabled(), [.. early, "y", "0", "0"]);
    Assert.Equal("daily 17:00-07:00", SavedKid.OnPc(RuleKind.Bedtime));

    // Nothing locks while the rules are disabled.
    await Run(new FakeInstalled(this), WithKid(), [.. early, "0", "0"]);
    Assert.Equal("daily 17:00-07:00", SavedKid.OnPc(RuleKind.Bedtime));
  }
}
