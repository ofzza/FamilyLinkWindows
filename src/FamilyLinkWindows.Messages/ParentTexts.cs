namespace FamilyLinkWindows.Messages;

/// <summary>What the parent's app says about the state of the PC. The words for the time are the same as for the child.</summary>
public static class ParentTexts
{
  /// <summary>The name of the app, in its windows and in the notifications.</summary>
  public const string AppName = "Family Link for Windows";

  /// <summary>Windows shows no more of it next to the icon.</summary>
  public const int LongestTip = 127;

  /// <summary>For the icon: that a parent is needed, or else each account in a line of its own.</summary>
  public static string Short(ParentState state, DateTimeOffset now)
  {
    var text = state.Problem is { NeedsParent: true } problem ? $"{AppName}\n{problem.Text}"
      : state.Accounts.Count == 0 ? $"{AppName}\nNothing is set up yet"
      : string.Join('\n', state.Accounts.Select(a => $"{a.Name}: {Headline(a, now)}{(LocksSoon(a, now) ? $", until {Texts.Clock(a.State.LocksAt!.Value, now)}" : "")}"));
    return text.Length > LongestTip ? text[..(LongestTip - 3)] + "..." : text;
  }

  /// <summary>What the account can do now.</summary>
  public static string Headline(ParentAccount account, DateTimeOffset now) => account switch
  {
    { IsEnabled: false } => "Rules disabled",
    { HasRules: false, State: { IsAllowed: true, LocksAt: null } } => "No rules yet",
    { State: { IsAllowed: true, LocksAt: null } } => "No lock planned",
    { State: { IsAllowed: true, LocksAt: { } at } } when !LocksSoon(account, now) => $"No lock until {Texts.Clock(at, now)}",
    _ => Texts.Headline(account.State, now),
  };

  private static bool LocksSoon(ParentAccount account, DateTimeOffset now) => account.IsEnabled && Texts.LocksSoon(account.State, now);

  /// <summary>When the account locks, or why it does not, or is locked.</summary>
  public static string? Below(ParentAccount account, DateTimeOffset now) => account switch
  {
    { IsEnabled: false } => "Nothing locks this account, and no time is counted.",
    { HasRules: false } => "What comes from Family Link does not apply yet, as it was never read.",
    _ => Texts.Below(account.State, now),
  };

  /// <summary>How the time comes about. While the rules are disabled, there is nothing to say.</summary>
  public static IReadOnlyList<string> Breakdown(ParentAccount account, DateTimeOffset now) => account.IsEnabled ? Texts.Breakdown(account.State, now) : [];

  public static string Follows(ParentAccount account) => account.Device is null ? "Every rule is set on this PC" : $"Follows {account.Device} of {account.Child}";

  /// <summary>How reading Family Link goes.</summary>
  public static string Reading(ParentState state, DateTimeOffset now) =>
    !state.UsesFamilyLink ? "Family Link is not used. Every rule is set on this PC."
      : state.Problem?.Text ?? (state.ReadAt is { } at ? $"Family Link was read at {Texts.Clock(at, now)}." : "Family Link was not read yet.");

  /// <summary>A time as people say it, without the day when it is clear.</summary>
  public static string Clock(DateTimeOffset at, DateTimeOffset now) => Texts.Clock(at, now);

  /// <inheritdoc cref="Clock(DateTimeOffset, DateTimeOffset)"/>
  public static string Clock(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo timeZone) => Texts.Clock(TimeZoneInfo.ConvertTime(at, timeZone), now);

  public static string NeedsParent(ReadingProblem problem) => $"The screen time rules cannot be read. {problem.Text}";
}
