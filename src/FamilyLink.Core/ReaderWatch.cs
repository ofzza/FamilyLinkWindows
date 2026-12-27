namespace FamilyLink.Core;

/// <summary>
/// Notices when whoever reads the rules has stopped, so that nobody could notice a failed read. The grace period then
/// starts at the last sign of life.
/// </summary>
/// <param name="StartedAt">When this program started. A reader that starts at the same time cannot have reported yet.</param>
/// <param name="StartAllowance">How long the reader gets after that, before its silence counts.</param>
/// <param name="ReadInterval">How often it reads.</param>
public sealed record ReaderWatch(DateTimeOffset StartedAt, TimeSpan StartAllowance, TimeSpan ReadInterval)
{
  /// <summary>How late a read can be, for example because the browser takes long to start.</summary>
  private static readonly TimeSpan Slack = TimeSpan.FromMinutes(10);

  /// <summary>The clock can be corrected a little between two looks at it.</summary>
  private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(1);

  /// <param name="lastSign">The last attempt to read, whether it worked or not, or <see langword="null"/> when there is none.</param>
  /// <param name="now">The time to decide for.</param>
  public bool IsSilent(DateTimeOffset? lastSign, DateTimeOffset now) =>
    now - StartedAt >= StartAllowance && !(IsBelievable(lastSign, now) && now - lastSign <= ReadInterval + Slack);

  /// <summary>Lets the grace period run when the reader is silent. A parent has to do something about that.</summary>
  public KnownRules Judge(KnownRules known, DateTimeOffset? lastSign, DateTimeOffset now) => !IsSilent(lastSign, now)
    ? known
    : known.Failed(IsBelievable(lastSign, now) ? lastSign!.Value : IsBelievable(known.ReadAt, now) ? known.ReadAt : DateTimeOffset.MinValue, needsParent: true);

  /// <summary>A time in the future would otherwise look like a reader that works for as long as it takes to get there.</summary>
  private static bool IsBelievable(DateTimeOffset? time, DateTimeOffset now) => time <= now + ClockTolerance;
}
