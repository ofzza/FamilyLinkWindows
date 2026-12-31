namespace FamilyLinkWindows.Messages;

/// <summary>
/// Decides whether somebody is at the PC, from the signs that the child's app finds. All times are by a clock that nobody can
/// set, such as the time since Windows was started.
/// </summary>
/// <param name="start">When it begins, which counts as a sign, as nobody knows what was before.</param>
public sealed class Presence(TimeSpan start)
{
  /// <summary>What the app sends to the decider: one of these two characters, again and again.</summary>
  public const byte Here = (byte)'h';

  /// <inheritdoc cref="Here"/>
  public const byte Away = (byte)'a';

  /// <summary>How often to send it.</summary>
  public static readonly TimeSpan ReportEvery = TimeSpan.FromSeconds(5);

  private TimeSpan _lastSign = start;

  /// <summary>Has to be called every second or so, as a sound can be short.</summary>
  /// <param name="now">The time.</param>
  /// <param name="lastInput">When the mouse or the keyboard was last used.</param>
  /// <param name="isPlaying">Whether there is a sound, or something plays media.</param>
  public void Look(TimeSpan now, TimeSpan lastInput, bool isPlaying)
  {
    var sign = isPlaying ? now : lastInput;
    _lastSign = sign > _lastSign ? sign : _lastSign;
  }

  /// <param name="now">The time.</param>
  /// <param name="pauseAfterMinutes">After how long without a sign nobody is there, or <see langword="null"/> when that does not matter.</param>
  public byte Report(TimeSpan now, int? pauseAfterMinutes) => pauseAfterMinutes is { } minutes && now - _lastSign >= TimeSpan.FromMinutes(minutes) ? Away : Here;
}
