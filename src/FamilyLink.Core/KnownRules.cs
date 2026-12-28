namespace FamilyLink.Core;

/// <summary>How long the last known rules keep applying when they cannot be read. Unlimited when <see langword="null"/>.</summary>
/// <param name="Offline">While Family Link cannot be reached.</param>
/// <param name="NeedsParent">When it only works again once a parent does something, such as signing in.</param>
public sealed record GracePeriods(TimeSpan? Offline, TimeSpan? NeedsParent)
{
  /// <summary>A parent has allowed more time, so none of them ends before this.</summary>
  public DateTimeOffset? ExtendedUntil { get; init; }
}

/// <summary>The rules as they were last read, and whether reading them has failed since.</summary>
public sealed record KnownRules(ScreenTimeRules Rules, DateTimeOffset ReadAt)
{
  /// <summary>When reading failed for the first time since then, or <see langword="null"/> when it works.</summary>
  public DateTimeOffset? FailingSince { get; init; }

  /// <summary>Whether a parent has to do something before reading can work again.</summary>
  public bool NeedsParent { get; init; }

  /// <summary>
  /// Another failed read. The first one counts for the start. Once a parent is needed, that stays so until a read
  /// works, as a child could otherwise turn it into being offline by unplugging the network.
  /// </summary>
  public KnownRules Failed(DateTimeOffset at, bool needsParent) =>
    this with { FailingSince = FailingSince ?? at, NeedsParent = NeedsParent || needsParent };

  /// <summary>When the grace period ends, or <see langword="null"/> when none is running, or it is unlimited.</summary>
  public DateTimeOffset? GraceEnds(GracePeriods periods)
  {
    var end = FailingSince + (NeedsParent ? periods.NeedsParent : periods.Offline);
    return end < periods.ExtendedUntil ? periods.ExtendedUntil : end;
  }
}
