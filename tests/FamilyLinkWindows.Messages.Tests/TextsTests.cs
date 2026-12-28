using System.Text.Json;

namespace FamilyLinkWindows.Messages.Tests;

public sealed class TextsTests
{
  // Friday 25 December 2026
  private static DateTimeOffset At(int hour, int day = 25) => new(2026, 12, day, hour, 0, 0, TimeSpan.FromHours(1));

  [Fact]
  public void TheWindow_SaysUntilWhenAndWhy()
  {
    var state = new ChildState(true, At(21), LockReason.Bedtime, null, null);

    Assert.Equal("You can use this PC until 21:00", Texts.Headline(state, At(18)));
    Assert.Equal("Then it locks: it is bedtime.", Texts.Details(state));
    Assert.Null(Texts.Problem(state, At(18)));
  }

  [Fact]
  public void WithoutAnEnd_ItSaysNoMore()
  {
    var state = new ChildState(true, null, null, null, null);

    Assert.Equal("You can use this PC", Texts.Headline(state, At(18)));
    Assert.Null(Texts.Details(state));
  }

  [Theory]
  [InlineData(LockReason.Parent, "A parent has locked it.")]
  [InlineData(LockReason.Bedtime, "It is bedtime.")]
  [InlineData(LockReason.SchoolTime, "It is school time.")]
  [InlineData(LockReason.RulesTooOld, "The screen time rules could not be read for too long.")]
  public void ALock_HasAReason(LockReason reason, string expected)
  {
    var state = new ChildState(false, null, reason, null, null);

    Assert.Equal("Locked", Texts.Headline(state, At(18)));
    Assert.Equal(expected, Texts.Details(state));
  }

  /// <summary>An unlimited grace period has no end that could be named.</summary>
  [Fact]
  public void AProblem_SaysWhenItLocks_IfItDoes()
  {
    Assert.Equal("The screen time rules cannot be read. Please get a parent. Without that, this PC locks at 20:00.",
      Texts.Problem(new(true, At(20), LockReason.RulesTooOld, At(12), At(20)), At(18)));
    Assert.Equal("The screen time rules cannot be read. Please get a parent.", Texts.Problem(new(true, null, null, At(12), null), At(18)));
  }

  /// <summary>The coming morning needs no day, and everything later does.</summary>
  [Theory]
  [InlineData(7, 26, "07:00")]
  [InlineData(13, 26, "Saturday 13:00")]
  [InlineData(7, 27, "Sunday 07:00")]
  public void TheDay_IsNamedWhenItMatters(int hour, int day, string expected) =>
    Assert.Equal($"You can use this PC until {expected}", Texts.Headline(new(true, At(hour, day), LockReason.Bedtime, null, null), At(18)));

  /// <summary>Windows can be set to any time zone by a child. The hours stay those of the rules.</summary>
  [Fact]
  public void TheTimeZoneOfTheRules_Counts() =>
    Assert.Equal("You can use this PC until 21:00", Texts.Headline(new(true, At(21), LockReason.Bedtime, null, null), At(18).ToOffset(TimeSpan.FromHours(-8))));

  [Fact]
  public void AState_ArrivesAsItWasSent()
  {
    var state = new ChildState(true, At(21), LockReason.RulesTooOld, At(12), At(21)) { Times = new([20, 3], 10, 45) };

    Assert.DoesNotContain('\n', state.ToLine());
    var arrived = ChildState.Parse(state.ToLine());
    Assert.Equal(state, arrived);
    Assert.Equal(TimeSpan.FromHours(1), arrived.LocksAt!.Value.Offset);
    Assert.NotEqual(state with { Times = state.Times with { BeforeLock = [20, 4] } }, arrived);
    Assert.ThrowsAny<JsonException>(() => ChildState.Parse("{}"));
    Assert.ThrowsAny<JsonException>(() => ChildState.Parse("null"));
  }
}
