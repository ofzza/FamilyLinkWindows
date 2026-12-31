namespace FamilyLinkWindows.Messages.Tests;

public sealed class PresenceTests
{
  private static TimeSpan At(int minute, int second = 0) => new(1, minute, second);

  /// <summary>Looks every second, as the app does. Returns the seconds after the start in which nobody was there.</summary>
  private static List<int> Run(int minutes, Func<int, bool>? hasInput = null, Func<int, bool>? isPlaying = null, int? pauseAfter = 5)
  {
    var presence = new Presence(At(0));
    // Long before the app was started.
    var lastInput = TimeSpan.Zero;
    List<int> away = [];
    for (var second = 0; second < minutes * 60; second++)
    {
      var now = At(0, second);
      lastInput = hasInput?.Invoke(second) == true ? now : lastInput;
      presence.Look(now, lastInput, isPlaying?.Invoke(second) == true);
      if (presence.Report(now, pauseAfter) == Presence.Away)
      {
        away.Add(second);
      }
    }
    return away;
  }

  /// <summary>Also for an app that was just started, as nobody knows what was before.</summary>
  [Fact]
  public void AfterFiveMinutesWithoutASign_NobodyIsThere()
  {
    var away = Run(8);

    Assert.Equal((300, 180), (away[0], away.Count));
  }

  [Fact]
  public void AnyInput_StartsOver()
  {
    var away = Run(20, hasInput: second => second is 290 or 700);

    Assert.Equal(Enumerable.Range(590, 110).Concat(Enumerable.Range(1000, 200)), away);
  }

  /// <summary>A film has quiet moments, and a chat beeps now and then.</summary>
  [Fact]
  public void AShortSound_IsASign_LikeInput()
  {
    Assert.Empty(Run(60, isPlaying: second => second % 240 == 0));
    Assert.Equal(360, Run(20, isPlaying: second => second <= 60)[0]);
  }

  [Fact]
  public void AParent_CanChooseWhen_OrNever()
  {
    Assert.Equal(60, Run(3, pauseAfter: 1)[0]);
    Assert.Empty(Run(120, pauseAfter: null));
  }
}
