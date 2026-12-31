namespace FamilyLinkWindows.Messages;

/// <summary>
/// Decides when the parent gets a notification: once when a parent is needed, and again after each sign-in to Windows, as
/// the app starts anew then. Has to be asked every second or so.
/// </summary>
public sealed class ParentNotices
{
  /// <summary>A browser that did not start once, for example, works again at the next try.</summary>
  private static readonly TimeSpan Patience = TimeSpan.FromMinutes(3);

  private DateTimeOffset? _since;
  private bool _isTold;

  /// <returns>The notification to show now, or <see langword="null"/>.</returns>
  public string? Next(ParentState state, DateTimeOffset now)
  {
    if (state.Problem is not { NeedsParent: true } problem)
    {
      _since = null;
      _isTold = false;
      return null;
    }
    // The clock can also be set back.
    _since = _since is null || _since > now ? now : _since;
    if (_isTold || now - _since < Patience)
    {
      return null;
    }
    _isTold = true;
    return ParentTexts.NeedsParent(problem);
  }
}
