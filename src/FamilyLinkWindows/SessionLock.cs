using System.ComponentModel;
using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows;

/// <param name="Id">The number that Windows gives it, which can be used again later.</param>
/// <param name="IsInUse">Whether somebody sees its desktop, and not a lock or sign-in screen.</param>
/// <param name="IsShown">Whether it is the one on a screen, even when that only shows its lock screen.</param>
internal sealed record WindowsSession(int Id, bool IsInUse, bool IsShown);

/// <summary>The sessions of Windows. Everything can fail with a <see cref="Win32Exception"/>.</summary>
internal interface IWindowsSessions
{
  IReadOnlyList<WindowsSession> List();

  /// <returns>The security identifier of whoever is signed in there, or <see langword="null"/> when nobody is.</returns>
  string? FindAccount(int session);

  /// <summary>Shows the sign-in screen instead. Programs stay open.</summary>
  void Disconnect(int session);
}

/// <summary>
/// Keeps Windows accounts out of their sessions, by disconnecting each session that is in use. Nothing is left of a lock
/// when this is no longer called, so an account can never stay locked by accident.
/// </summary>
/// <param name="sessions">The sessions of Windows.</param>
/// <param name="log">Where to report problems.</param>
/// <param name="programs">Mutes the sound first, as programs go on in a disconnected session, or <see langword="null"/> to leave it on.</param>
internal sealed class SessionLock(IWindowsSessions sessions, ILogger log, ISessionPrograms? programs = null)
{
  /// <summary>Muting fails without a desktop, so the lock waits for it. It normally takes a tenth of this.</summary>
  private static readonly TimeSpan LongestMute = TimeSpan.FromSeconds(1);

  /// <summary>Windows needs a moment, and trying more often would not make it faster.</summary>
  private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(1);

  /// <summary>After how many attempts without an error it is reported that they do not help.</summary>
  private const int ManyAttempts = 5;

  private sealed record Attempt(DateTimeOffset At, int Count);

  private readonly Dictionary<int, Attempt> _attempts = [];

  /// <summary>
  /// The accounts that had to be locked already the last time. Only the sessions that are shown when a lock begins are muted,
  /// as the desktop would otherwise be shown for longer at each early sign-in.
  /// </summary>
  private readonly HashSet<string> _held = new(StringComparer.OrdinalIgnoreCase);
  private bool _muteReported;

  /// <summary>Problems that are reported already, by session. Those with the list itself have no session.</summary>
  private readonly Dictionary<int, string> _reported = [];
  private const int NoSession = -1;

  /// <summary>Disconnects these accounts where they are in use. Has to be called again and again, as they can sign in again.</summary>
  /// <param name="accounts">The names of the accounts to keep out, by their security identifiers.</param>
  /// <param name="now">The time, to wait between two attempts.</param>
  public void Hold(IReadOnlyDictionary<string, string> accounts, DateTimeOffset now)
  {
    if (accounts.Count == 0)
    {
      _attempts.Clear();
      _held.Clear();
      return;
    }
    IReadOnlyList<WindowsSession> all = [];
    if (!Try(NoSession, "The Windows sessions cannot be listed", () => all = sessions.List()))
    {
      return;
    }
    foreach (var gone in _attempts.Keys.Concat(_reported.Keys).Where(id => id != NoSession && !all.Any(s => s.Id == id && s.IsInUse)).Distinct().ToList())
    {
      _attempts.Remove(gone);
      _reported.Remove(gone);
    }
    _held.RemoveWhere(id => !accounts.ContainsKey(id));
    var mutes = programs is not null && accounts.Keys.Any(id => !_held.Contains(id));
    // Music also plays on behind the lock screen, for example after Win+L. A session that is not shown is left alone, as
    // muting would then be for whoever uses the PC instead.
    foreach (var session in all.Where(s => s.IsInUse || mutes && s.IsShown))
    {
      var last = _attempts.GetValueOrDefault(session.Id);
      // The clock can also be set back.
      if (last is not null && (now - last.At).Duration() < RetryAfter)
      {
        continue;
      }
      string? account = null;
      if (!Try(session.Id, "It cannot be found out who uses a Windows session", () => account = sessions.FindAccount(session.Id)))
      {
        _attempts[session.Id] = new(now, 1);
        continue;
      }
      if (account is null || !accounts.TryGetValue(account, out var name))
      {
        _attempts.Remove(session.Id);
        continue;
      }
      if (!_held.Contains(account))
      {
        Mute(session.Id, account, name);
      }
      if (!session.IsInUse)
      {
        continue;
      }
      var attempt = new Attempt(now, (last?.Count ?? 0) + 1);
      _attempts[session.Id] = attempt;
      if (Try(session.Id, $"{name} cannot be locked", () => sessions.Disconnect(session.Id)) && attempt.Count == ManyAttempts)
      {
        log.LogError("{Account} is still not locked after {Count} attempts.", name, attempt.Count);
      }
    }
    _held.UnionWith(accounts.Keys);
  }

  private void Mute(int session, string account, string name)
  {
    if (programs is null)
    {
      return;
    }
    string? problem = null;
    try
    {
      problem = programs.Mute(session, account, LongestMute) ? null : "It did not work in time.";
    }
    catch (Win32Exception e)
    {
      problem = $"{e.Message} (error {e.NativeErrorCode})";
    }
    if (problem is not null && !_muteReported)
    {
      log.LogWarning("The sound could not be muted for {Account}: {Problem}", name, problem);
    }
    _muteReported = problem is not null;
  }

  /// <summary>One problem must not keep the other sessions open, and is only reported once.</summary>
  private bool Try(int session, string problem, Action action)
  {
    try
    {
      action();
      if (session == NoSession)
      {
        _reported.Remove(session);
      }
      return true;
    }
    catch (Win32Exception e)
    {
      var text = $"{problem}: {e.Message} (error {e.NativeErrorCode}).";
      if (_reported.GetValueOrDefault(session) != text)
      {
        log.LogError("{Problem}", text);
      }
      _reported[session] = text;
      return false;
    }
  }
}
