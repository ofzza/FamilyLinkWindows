namespace FamilyLinkWindows.Messages.Tests;

public sealed class ParentStateTests
{
  // Friday 25 December 2026
  private static DateTimeOffset At(int hour, int minute = 0, int day = 25) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(1));

  private static ParentAccount Kid(ChildState? state = null, bool isEnabled = true, bool hasRules = true, string name = "kid") =>
    new("S-1-5-21-1-1-1-1001", name, "Ana", "Phone 1", isEnabled, hasRules, state ?? new(true, null, null, null, null));

  private static ChildState LocksAt(DateTimeOffset at) => new(true, at, LockReason.Bedtime, null, null);

  private static readonly ReadingProblem SignedOut = new("The Google sign-in has expired.", NeedsParent: true, NeedsSignIn: true);
  private static readonly ReadingProblem Offline = new("Family Link cannot be reached.", NeedsParent: false, NeedsSignIn: false);

  [Fact]
  public void AState_ArrivesAsItWasSent_AndIsEqualWhenItSaysTheSame()
  {
    var state = new ParentState([Kid(LocksAt(At(21, 30)) with { MinutesLeft = 10, ExtraEnds = At(20) }), Kid(name: "ivo", isEnabled: false)], At(17), SignedOut);

    Assert.Equal(state, ParentState.Parse(state.ToLine()));
    Assert.DoesNotContain('\n', state.ToLine());
    Assert.NotEqual(state, state with { Accounts = [state.Accounts[0]] });
    Assert.NotEqual(state, state with { Problem = null });
    Assert.NotEqual(state, state with { UsesFamilyLink = false });
    Assert.Equal(state.GetHashCode(), ParentState.Parse(state.ToLine()).GetHashCode());
  }

  [Theory]
  [InlineData(35, "35 minutes left", "This PC locks at 18:35.", "kid: 35 minutes left, until 18:35")]
  [InlineData(2 * 24 * 60, "No lock until Sunday 18:00", null, "kid: No lock until Sunday 18:00")]
  public void AnAccount_ShowsTheTimeThatTheChildSees(int minutes, string headline, string? below, string tip)
  {
    var kid = Kid(LocksAt(At(18).AddMinutes(minutes)));

    Assert.Equal((headline, below), (ParentTexts.Headline(kid, At(18)), ParentTexts.Below(kid, At(18))));
    Assert.Equal(tip, ParentTexts.Short(new([kid], At(17), null), At(18)));
    Assert.Equal(["Why it locks: it is bedtime"], ParentTexts.Breakdown(kid, At(18)));
    Assert.Equal("Follows Phone 1 of Ana", ParentTexts.Follows(kid));
  }

  [Fact]
  public void ALockedAccount_SaysWhy() =>
    Assert.Equal(("Locked", "It is bedtime."), (ParentTexts.Headline(Kid(new(false, null, LockReason.Bedtime, null, null)), At(22)), ParentTexts.Below(Kid(new(false, null, LockReason.Bedtime, null, null)), At(22))));

  /// <summary>What would apply must not look as if it did.</summary>
  [Fact]
  public void WithoutRulesThatApply_NothingLooksLikeALock()
  {
    var locked = new ChildState(false, null, LockReason.Bedtime, null, null) { MinutesLeft = 0 };

    Assert.Equal("Rules disabled", ParentTexts.Headline(Kid(locked, isEnabled: false), At(22)));
    Assert.Equal("Nothing locks this account, and no time is counted.", ParentTexts.Below(Kid(locked, isEnabled: false), At(22)));
    Assert.Empty(ParentTexts.Breakdown(Kid(locked, isEnabled: false), At(22)));
    Assert.Equal("kid: Rules disabled", ParentTexts.Short(new([Kid(LocksAt(At(23)), isEnabled: false)], At(17), null), At(22)));
    Assert.Equal("No rules yet", ParentTexts.Headline(Kid(hasRules: false), At(22)));
    Assert.Equal("No lock planned", ParentTexts.Headline(Kid(), At(22)));
    Assert.Null(ParentTexts.Below(Kid(), At(22)));
  }

  /// <summary>Bedtime on the PC applies already, although the daily limit from Family Link is not known yet.</summary>
  [Fact]
  public void WhatIsKnown_IsShown_WhileTheRestIsMissing()
  {
    var kid = Kid(LocksAt(At(18, 35)), hasRules: false);

    Assert.Equal(("35 minutes left", "What comes from Family Link does not apply yet, as it was never read."), (ParentTexts.Headline(kid, At(18)), ParentTexts.Below(kid, At(18))));
    Assert.Equal("kid: 35 minutes left, until 18:35", ParentTexts.Short(new([kid], At(17), null), At(18)));
  }

  [Fact]
  public void WithoutFamilyLink_ThatIsNoProblem()
  {
    var state = new ParentState([Kid() with { Child = null, Device = null }], null, null) { UsesFamilyLink = false };

    Assert.Equal("Every rule is set on this PC", ParentTexts.Follows(state.Accounts[0]));
    Assert.Equal("Family Link is not used. Every rule is set on this PC.", ParentTexts.Reading(state, At(18)));
    Assert.Equal(state, ParentState.Parse(state.ToLine()));
  }

  /// <summary>Windows refuses a longer text, and the app would end.</summary>
  [Fact]
  public void TheIcon_HasRoomForEverybody()
  {
    var many = new ParentState([.. Enumerable.Range(1, 9).Select(i => Kid(LocksAt(At(21)), name: $"child number {i}"))], At(17), null);

    Assert.Equal(ParentTexts.LongestTip, ParentTexts.Short(many, At(18)).Length);
    Assert.EndsWith("...", ParentTexts.Short(many, At(18)), StringComparison.Ordinal);
    Assert.Equal("Family Link for Windows\nThe Google sign-in has expired.", ParentTexts.Short(many with { Problem = SignedOut }, At(18)));
    // It works again by itself, so the accounts matter more.
    Assert.StartsWith("child number 1: 3 hours left", ParentTexts.Short(many with { Problem = Offline }, At(18)), StringComparison.Ordinal);
    Assert.Equal("Family Link for Windows\nNothing is set up yet", ParentTexts.Short(new([], null, null), At(18)));
  }

  [Fact]
  public void HowReadingGoes_IsSaid()
  {
    Assert.Equal("Family Link was not read yet.", ParentTexts.Reading(new([], null, null), At(18)));
    Assert.Equal("Family Link was read at 17:55.", ParentTexts.Reading(new([], At(17, 55), null), At(18)));
    Assert.Equal("Family Link cannot be reached.", ParentTexts.Reading(new([], At(17, 55), Offline), At(18)));
  }

  [Fact]
  public void AParentIsTold_OnceForEachTimeThatTheyAreNeeded()
  {
    var notices = new ParentNotices();
    var good = new ParentState([Kid()], At(17), null);
    var bad = good with { Problem = SignedOut };

    Assert.Null(notices.Next(good, At(18)));
    Assert.Null(notices.Next(bad, At(18)));
    Assert.Null(notices.Next(bad, At(18, 2)));
    Assert.Equal("The screen time rules cannot be read. The Google sign-in has expired.", notices.Next(bad, At(18, 3)));
    Assert.Null(notices.Next(bad with { ReadAt = At(18, 3) }, At(23)));

    Assert.Null(notices.Next(good, At(23, 1)));
    Assert.Null(notices.Next(bad, At(23, 2)));
    Assert.NotNull(notices.Next(bad, At(23, 5)));
  }

  /// <summary>A parent can do nothing about a connection that is gone for a while, and a short problem solves itself.</summary>
  [Fact]
  public void NobodyIsTold_AboutWhatSolvesItself()
  {
    var notices = new ParentNotices();
    var good = new ParentState([Kid()], At(17), null);

    Assert.Null(notices.Next(good with { Problem = Offline }, At(18)));
    Assert.Null(notices.Next(good with { Problem = Offline }, At(20)));
    Assert.Null(notices.Next(good with { Problem = SignedOut }, At(20, 1)));
    Assert.Null(notices.Next(good, At(20, 2)));
    Assert.Null(notices.Next(good with { Problem = SignedOut }, At(20, 5)));
  }

  /// <summary>The clock is set back by a day in between.</summary>
  [Fact]
  public void AClockThatIsSetBack_DoesNotSilenceIt()
  {
    var notices = new ParentNotices();
    var bad = new ParentState([Kid()], At(17), SignedOut);

    Assert.Null(notices.Next(bad, At(18)));
    Assert.Null(notices.Next(bad, At(18, day: 24)));
    Assert.NotNull(notices.Next(bad, At(18, 3, day: 24)));
  }
}
