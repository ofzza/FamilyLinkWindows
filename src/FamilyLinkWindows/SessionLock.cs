using System.ComponentModel;
using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows;

/// <param name="Id">The number that Windows gives it, which can be used again later.</param>
/// <param name="IsInUse">Whether somebody sees its desktop, and not a lock or sign-in screen.</param>
internal sealed record WindowsSession(int Id, bool IsInUse);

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
internal sealed class SessionLock(IWindowsSessions sessions, ILogger log)
{
  /// <summary>Windows needs a moment, and trying more often would not make it faster.</summary>
  private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(1);

  /// <summary>After how many attempts without an error it is reported that they do not help.</summary>
  private const int ManyAttempts = 5;

  private sealed record Attempt(DateTimeOffset At, int Count);

  private readonly Dictionary<int, Attempt> _attempts = [];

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
      return;
    }
    IReadOnlyList<WindowsSession> inUse = [];
    if (!Try(NoSession, "The Windows sessions cannot be listed", () => inUse = [.. sessions.List().Where(s => s.IsInUse)]))
    {
      return;
    }
    foreach (var gone in _attempts.Keys.Concat(_reported.Keys).Where(id => id != NoSession && !inUse.Any(s => s.Id == id)).Distinct().ToList())
    {
      _attempts.Remove(gone);
      _reported.Remove(gone);
    }
    foreach (var session in inUse)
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
      var attempt = new Attempt(now, (last?.Count ?? 0) + 1);
      _attempts[session.Id] = attempt;
      if (Try(session.Id, $"{name} cannot be locked", () => sessions.Disconnect(session.Id)) && attempt.Count == ManyAttempts)
      {
        log.LogError("{Account} is still not locked after {Count} attempts.", name, attempt.Count);
      }
    }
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
