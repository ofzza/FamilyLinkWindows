using System.Text.Json;

namespace FamilyLinkWindows.Messages.Tests;

public sealed class TextsTests
{
  // Friday 25 December 2026
  private static DateTimeOffset At(int hour, int day = 25) => new(2026, 12, day, hour, 0, 0, TimeSpan.FromHours(1));

  /// <summary>What matters to the child is how much time is left, and when it ends.</summary>
  [Theory]
  [InlineData(1, "1 minute left", "This PC locks at 18:01.")]
  [InlineData(35, "35 minutes left", "This PC locks at 18:35.")]
  [InlineData(60, "1 hour left", "This PC locks at 19:00.")]
  [InlineData(121, "2 hours 1 minute left", "This PC locks at 20:01.")]
  [InlineData(24 * 60, "24 hours left", "This PC locks on Saturday 18:00.")]
  [InlineData(24 * 60 + 1, "You can use this PC until Saturday 18:01", null)]
  public void TheWindow_SaysHowMuchTimeIsLeft_AndWhenItLocks(int minutes, string headline, string? below)
  {
    var state = new ChildState(true, At(18).AddMinutes(minutes), LockReason.Bedtime, null, null);

    Assert.Equal(headline, Texts.Headline(state, At(18)));
    Assert.Equal(below, Texts.Below(state, At(18)));
    Assert.Null(Texts.Problem(state));
  }

  /// <summary>A started minute is still left, and the app can have the old state for a moment after the end.</summary>
  [Theory]
  [InlineData(-61, "2 minutes left")]
  [InlineData(-1, "1 minute left")]
  [InlineData(5, "1 minute left")]
  public void WhileThePCCanBeUsed_ThereIsNeverNothingLeft(int seconds, string expected) =>
    Assert.Equal(expected, Texts.Headline(new(true, At(21), LockReason.Bedtime, null, null), At(21).AddSeconds(seconds)));

  [Fact]
  public void WithoutAnEnd_ItSaysNoMore()
  {
    var state = new ChildState(true, null, null, null, null);

    Assert.Equal("You can use this PC", Texts.Headline(state, At(18)));
    Assert.Equal("You can use this PC", Texts.Short(state, At(18)));
    Assert.Null(Texts.Below(state, At(18)));
    Assert.Empty(Texts.Breakdown(state, At(18)));
  }

  [Theory]
  [InlineData(LockReason.Parent, "A parent has locked it.")]
  [InlineData(LockReason.Bedtime, "It is bedtime.")]
  [InlineData(LockReason.SchoolTime, "It is school time.")]
  [InlineData(LockReason.DailyLimit, "The time for today is used up.")]
  [InlineData(LockReason.RulesTooOld, "The screen time rules could not be read for too long.")]
  public void ALock_HasAReason(LockReason reason, string expected)
  {
    var state = new ChildState(false, null, reason, null, null) { MinutesLeft = 0 };

    Assert.Equal("Locked", Texts.Headline(state, At(18)));
    Assert.Equal("Locked", Texts.Short(state, At(18)));
    Assert.Equal(expected, Texts.Below(state, At(18)));
    Assert.Empty(Texts.Breakdown(state, At(18)));
  }

  /// <summary>
  /// Two amounts of time next to each other looked like a contradiction: "until 21:00" by extra time, and "10 minutes left
  /// today" of the daily limit. So only the details have the second.
  /// </summary>
  [Fact]
  public void TheParts_AreOnlyInTheDetails()
  {
    var state = new ChildState(true, At(21), LockReason.DailyLimit, null, null) { MinutesLeft = 10, ExtraEnds = At(21), BonusEnds = At(19) };

    Assert.Equal("3 hours left", Texts.Headline(state, At(18)));
    Assert.Equal("This PC locks at 21:00.", Texts.Below(state, At(18)));
    Assert.Equal("3 hours left, until 21:00", Texts.Short(state, At(18)));
    Assert.Equal(["Why it locks: the time for today is used up", "Daily limit: 10 minutes left", "Extra time: 3 hours left", "Bonus time: 1 hour left"], Texts.Breakdown(state, At(18)));
    // Bonus time is over then, and the app can still have the old state.
    Assert.Equal(3, Texts.Breakdown(state, At(19)).Count);
    Assert.Contains("Bonus time: 1 minute left", Texts.Breakdown(state, At(19).AddSeconds(-1)));
    Assert.Contains("Daily limit: used up", Texts.Breakdown(state with { MinutesLeft = 0 }, At(18)));
    Assert.Equal(["Why it locks: it is bedtime"], Texts.Breakdown(new(true, At(21), LockReason.Bedtime, null, null), At(18)));
  }

  /// <summary>
  /// A grace period that begins at 01:00 ends one day later. "Until 01:00" would look like something that is over, and the
  /// icon would not say what is wrong.
  /// </summary>
  [Fact]
  public void AProblemInTheNight_NamesTheDay_AlsoAtTheIcon() => Assert.Equal(
    "23 hours left, until Saturday 01:00\nThe screen time rules cannot be read",
    Texts.Short(new(true, At(1, day: 26), LockReason.RulesTooOld, At(1), At(1, day: 26)), At(2)));

  /// <summary>
  /// The window always says that a parent is needed, as the child has to do something. A notification also says what happens
  /// otherwise. An unlimited grace period has no end that could be named.
  /// </summary>
  [Fact]
  public void AProblem_IsAlwaysShown_AndTheReminderSaysWhenItLocks()
  {
    var limited = new ChildState(true, At(20), LockReason.RulesTooOld, At(12), At(20));
    var unlimited = new ChildState(true, null, null, At(12), null);

    Assert.All([limited, unlimited], s => Assert.Equal("The screen time rules cannot be read. Please get a parent.", Texts.Problem(s)));
    Assert.Equal("The screen time rules cannot be read. Please get a parent. Without that, this PC locks at 20:00.", Texts.Reminder(limited, At(18)));
    Assert.Equal("The screen time rules cannot be read. Please get a parent.", Texts.Reminder(unlimited, At(18)));
    Assert.Null(Texts.Reminder(new(true, At(20), LockReason.Bedtime, null, null), At(18)));
    Assert.Contains("Last known rules: until 20:00", Texts.Breakdown(limited, At(18)));
    Assert.Empty(Texts.Breakdown(unlimited, At(18)));
  }

  /// <summary>Windows shows 127 characters at most, and what comes last would be cut off.</summary>
  [Fact]
  public void TheIcon_HasRoomForTheLongestText()
  {
    var longest = Texts.Short(new(true, new(2027, 9, 25, 12, 59, 0, TimeSpan.FromHours(1)), LockReason.RulesTooOld, At(1), At(20)), At(2));

    Assert.Equal("You can use this PC until 25 September 12:59\nThe screen time rules cannot be read", longest);
    Assert.InRange(longest.Length, 1, 127);
  }

  /// <summary>The coming morning needs no day, and everything later does.</summary>
  [Theory]
  [InlineData(7, 26, "13 hours left, until 07:00")]
  [InlineData(13, 26, "19 hours left, until Saturday 13:00")]
  [InlineData(7, 27, "You can use this PC until Sunday 07:00")]
  public void TheDay_IsNamedWhenItMatters(int hour, int day, string expected) =>
    Assert.Equal(expected, Texts.Short(new(true, At(hour, day), LockReason.Bedtime, null, null), At(18)));

  /// <summary>Windows can be set to any time zone by a child. The hours stay those of the rules.</summary>
  [Fact]
  public void TheTimeZoneOfTheRules_Counts() =>
    Assert.Equal("This PC locks at 21:00.", Texts.Below(new(true, At(21), LockReason.Bedtime, null, null), At(18).ToOffset(TimeSpan.FromHours(-8))));

  [Fact]
  public void AState_ArrivesAsItWasSent()
  {
    var state = new ChildState(true, At(21), LockReason.RulesTooOld, At(12), At(21)) { Times = new([20, 3], 10, 45), MinutesLeft = 5, BonusEnds = At(20), ExtraEnds = At(19) };

    Assert.DoesNotContain('\n', state.ToLine());
    var arrived = ChildState.Parse(state.ToLine());
    Assert.Equal(state, arrived);
    Assert.Equal(TimeSpan.FromHours(1), arrived.LocksAt!.Value.Offset);
    Assert.NotEqual(state with { Times = state.Times with { BeforeLock = [20, 4] } }, arrived);
    Assert.ThrowsAny<JsonException>(() => ChildState.Parse("{}"));
    Assert.ThrowsAny<JsonException>(() => ChildState.Parse("null"));
  }
}
