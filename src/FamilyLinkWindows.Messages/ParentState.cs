using System.Text.Json;

namespace FamilyLinkWindows.Messages;

/// <summary>What applies to the Windows account of a child, for the parent.</summary>
/// <param name="Id">The security identifier.</param>
/// <param name="Name">The name of the Windows account.</param>
/// <param name="Child">The name of the child in Family Link, or <see langword="null"/> when the account follows no device.</param>
/// <param name="Device">The name of the followed device, or <see langword="null"/>.</param>
/// <param name="IsEnabled">Whether the rules apply.</param>
/// <param name="HasRules">Whether every rule is known. What comes from Family Link is missing until it was read once.</param>
/// <param name="State">The same that the child's app gets, or would get if the rules were enabled.</param>
public sealed record ParentAccount(string Id, string Name, string? Child, string? Device, bool IsEnabled, bool HasRules, ChildState State);

/// <summary>Why the rules cannot be read.</summary>
/// <param name="Text">What to tell the parent.</param>
/// <param name="NeedsParent">Whether it only works again once a parent does something.</param>
/// <param name="NeedsSignIn">Whether that is signing in to Google.</param>
public sealed record ReadingProblem(string Text, bool NeedsParent, bool NeedsSignIn);

/// <summary>What the parent's app shows. Unlike the state for a child, it names the family, so only a parent may get it.</summary>
/// <param name="Accounts">The Windows accounts that are set up.</param>
/// <param name="ReadAt">When Family Link was last asked, in the time zone of the rules, or <see langword="null"/> when it never was.</param>
/// <param name="Problem">Why that did not work, or <see langword="null"/>.</param>
public sealed record ParentState(IReadOnlyList<ParentAccount> Accounts, DateTimeOffset? ReadAt, ReadingProblem? Problem) : IAppState
{
  /// <summary>Whether a parent has signed in to Google. Without that, every rule is set on the PC.</summary>
  public bool UsesFamilyLink { get; init; } = true;

  public string ToLine() => JsonSerializer.Serialize(this, ChildState.Format);

  /// <exception cref="JsonException">It is something else.</exception>
  public static ParentState Parse(string line) => JsonSerializer.Deserialize<ParentState>(line, ChildState.Format) ?? throw new JsonException("The message is empty.");

  /// <summary>Lists are otherwise only equal to themselves, and an unchanged state would be sent again and again.</summary>
  public bool Equals(ParentState? other) => other is not null && Accounts.SequenceEqual(other.Accounts) && ReadAt == other.ReadAt && Problem == other.Problem && UsesFamilyLink == other.UsesFamilyLink;

  public override int GetHashCode() => HashCode.Combine(Accounts.Count, ReadAt, Problem);
}
