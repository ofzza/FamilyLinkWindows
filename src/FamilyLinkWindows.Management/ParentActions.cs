using FamilyLink.Core;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>What the changes of a parent mean, so that <c>--setup</c> and the parent's app do the same.</summary>
internal static class ParentActions
{
  /// <summary>For more than that, a parent can disable the rules. A lock that is further ahead is not worth putting off yet.</summary>
  public static readonly TimeSpan LongestExtraTime = TimeSpan.FromDays(1);

  /// <summary>Whether there is a lock that extra time can put off.</summary>
  public static bool CanPutOff(ChildState state, DateTimeOffset now) => !state.IsAllowed || state.LocksAt - now <= LongestExtraTime;

  /// <summary>What extra time is added to: the next lock, or now when the account is locked.</summary>
  public static DateTimeOffset ExtraTimeStart(ChildState state, DateTimeOffset now) => state is { IsAllowed: true, LocksAt: { } at } ? at : now;

  public static ExtraTime PlanExtraTime(ChildState state, TimeSpan amount, DateTimeOffset now) => new(now, (ExtraTimeStart(state, now) + amount).ToUniversalTime());

  /// <param name="end">When the grace period ends, or has ended.</param>
  /// <param name="amount">How much longer the last known rules should apply.</param>
  /// <param name="now">The time.</param>
  public static DateTimeOffset PlanGraceEnd(DateTimeOffset end, TimeSpan amount, DateTimeOffset now) => (end > now ? end : now) + amount;

  /// <summary>Whether a lock by a parent would change anything. It also lasts when something else locks the account now.</summary>
  public static bool CanLock(ChildState state) => state is not { IsAllowed: false, Reason: LockReason.Parent };

  /// <summary>Whether an unlock would help. It does not once the rules are too old, as nobody knows then what applies.</summary>
  public static bool CanUnlock(ChildState state) => state is { IsAllowed: false, Reason: not LockReason.RulesTooOld };

  /// <summary>Whether two security identifiers mean the same account.</summary>
  public static bool IsSame(string id, string? other) => string.Equals(id, other, StringComparison.OrdinalIgnoreCase);
}
