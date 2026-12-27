using FamilyLink.Core;

namespace FamilyLink.Reader;

/// <summary>A supervised child in the family of the signed-in parent.</summary>
public sealed record Child(string Id, string Name, IReadOnlyList<Device> Devices)
{
  /// <summary>The address of the child's Google account, if Family Link names it. It tells apart children with similar names.</summary>
  public string? Email { get; init; }
}

/// <summary>One of a child's Family Link devices.</summary>
public sealed record Device(string Id, string Name);

/// <summary>Reads Family Link as the signed-in parent. It never changes anything there.</summary>
public interface IFamilyLinkReader : IAsyncDisposable
{
  /// <summary>Lists the children that the parent supervises, with their devices.</summary>
  /// <exception cref="FamilyLinkException">Family Link could not be read.</exception>
  Task<IReadOnlyList<Child>> ListChildrenAsync(CancellationToken cancellationToken = default);

  /// <summary>Reads the rules that apply to each device of a child, by the id of the device.</summary>
  /// <param name="childId">The child, from <see cref="ListChildrenAsync"/>.</param>
  /// <param name="now">The time of the read.</param>
  /// <param name="timeZone">The time zone that the hours in the rules are meant in, as Family Link does not say.</param>
  /// <param name="cancellationToken">Ends the read.</param>
  /// <exception cref="FamilyLinkException">Family Link could not be read, or not everything in its answer is understood.</exception>
  Task<IReadOnlyDictionary<string, ScreenTimeRules>> ReadRulesAsync(string childId, DateTimeOffset now, TimeZoneInfo timeZone, CancellationToken cancellationToken = default);

  /// <summary>Opens a window in which the parent signs in to Google, and waits until it is closed.</summary>
  /// <param name="startOver">Forgets the current sign-in first, to use another Google account.</param>
  /// <param name="cancellationToken">Ends the waiting. The window stays open.</param>
  /// <exception cref="FamilyLinkException">The window could not be opened.</exception>
  Task SignInAsync(bool startOver, CancellationToken cancellationToken = default);
}
