using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>
/// What the child's app has last reported about whether somebody is at the PC. It comes from a program that the child
/// controls, so only two characters mean something. When in doubt, somebody is there, and the time counts.
/// </summary>
internal sealed class AwayReport(TimeProvider time)
{
  /// <summary>An app that has stopped reporting must not pause the count for good.</summary>
  public static readonly TimeSpan Longest = 3 * Presence.ReportEvery;

  private const long Never = long.MinValue;

  /// <summary>When the app last said that nobody is there. The connection and the decider work at the same time.</summary>
  private long _awayAt = Never;

  public bool IsAway => Interlocked.Read(ref _awayAt) is var at && at != Never && time.GetElapsedTime(at) <= Longest;

  /// <param name="received">Whatever has arrived. The last character that means something counts.</param>
  public void Receive(ReadOnlySpan<byte> received)
  {
    var last = received.LastIndexOfAny(Presence.Here, Presence.Away);
    if (last >= 0)
    {
      Interlocked.Exchange(ref _awayAt, received[last] == Presence.Away ? time.GetTimestamp() : Never);
    }
  }
}
