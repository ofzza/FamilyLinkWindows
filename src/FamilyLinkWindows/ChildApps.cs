using System.ComponentModel;
using FamilyLinkWindows.Messages;
using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows;

/// <summary>A child's app that was started. Disposing of it ends it.</summary>
internal interface IChildApp : IDisposable
{
  bool HasEnded { get; }

  /// <summary>Never waits for the app, as a child could stop it on purpose.</summary>
  void Send(ChildState state);

  /// <summary>Whether it reports that nobody is at the PC.</summary>
  bool IsAway { get; }
}

/// <summary>Starts programs in a session, with the rights of whoever uses it. Everything can fail with a <see cref="Win32Exception"/>.</summary>
internal interface IChildPrograms
{
  /// <param name="session">Where to start it.</param>
  /// <param name="account">Who has to be signed in there, by the security identifier.</param>
  /// <param name="isNew">Whether the app was never started for this account before.</param>
  IChildApp Start(int session, string account, bool isNew);

  /// <summary>Mutes the sound of the PC.</summary>
  /// <param name="session"><inheritdoc cref="Start" path="/param[@name='session']"/></param>
  /// <param name="account"><inheritdoc cref="Start" path="/param[@name='account']"/></param>
  /// <param name="longest">How long to wait for that.</param>
  /// <returns>Whether it worked in that time.</returns>
  bool Mute(int session, string account, TimeSpan longest);
}

/// <summary>
/// Keeps the child's app running for the accounts whose rules are enabled, and tells it what applies. Locking never depends on
/// this.
/// </summary>
/// <param name="sessions">The sessions of Windows.</param>
/// <param name="programs">Starts the app.</param>
/// <param name="log">Where to report problems.</param>
/// <param name="memory">Knows where the app was started before, or <see langword="null"/> when that does not matter.</param>
internal sealed class ChildApps(IWindowsSessions sessions, IChildPrograms programs, ILogger log, UsedTime? memory = null) : IDisposable
{
  private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);
  private static readonly TimeSpan LongPause = TimeSpan.FromMinutes(1);

  /// <summary>An app that ends sooner than this has probably not worked.</summary>
  private static readonly TimeSpan Quick = TimeSpan.FromSeconds(30);
  private const int ManyQuickEnds = 5;

  private sealed class Running(string account)
  {
    public string Account { get; } = account;
    public IChildApp? App { get; set; }
    public ChildState? Sent { get; set; }

    /// <summary>When it was started, or has ended.</summary>
    public DateTimeOffset Since { get; set; }
    public int QuickEnds { get; set; }
  }

  private readonly Dictionary<int, Running> _running = [];
  private string? _reported;

  /// <summary>Has to be called again and again, as children sign in and end the app.</summary>
  /// <param name="accounts">The names of the accounts and what applies to them, by their security identifiers.</param>
  /// <param name="now">The time, to wait before starting it again.</param>
  public void Keep(IReadOnlyDictionary<string, (string Name, ChildState State)> accounts, DateTimeOffset now)
  {
    if (accounts.Count == 0 && _running.Count == 0)
    {
      return;
    }
    try
    {
      var all = sessions.List();
      foreach (var (id, running) in _running.Where(r => !accounts.ContainsKey(r.Value.Account) || !all.Any(s => s.Id == r.Key)).ToList())
      {
        running.App?.Dispose();
        _running.Remove(id);
      }
      foreach (var session in all)
      {
        Keep(session, accounts, now);
      }
    }
    catch (Win32Exception e)
    {
      Report($"The child's app cannot be started: {e.Message} (error {e.NativeErrorCode}).");
    }
  }

  /// <summary>Whether nobody is at the PC in that session. Without the app, nobody knows, and somebody is.</summary>
  public bool IsAway(int session) => _running.GetValueOrDefault(session)?.App is { HasEnded: false, IsAway: true };

  public void Dispose()
  {
    foreach (var running in _running.Values)
    {
      running.App?.Dispose();
    }
    _running.Clear();
  }

  private void Keep(WindowsSession session, IReadOnlyDictionary<string, (string Name, ChildState State)> accounts, DateTimeOffset now)
  {
    var running = _running.GetValueOrDefault(session.Id);
    if (running?.App is { HasEnded: true } ended)
    {
      ended.Dispose();
      running.App = null;
      running.QuickEnds = Passed(running.Since, now) < Quick ? running.QuickEnds + 1 : 0;
      running.Since = now;
      if (running.QuickEnds == ManyQuickEnds)
      {
        Report($"The child's app of {accounts[running.Account].Name} keeps ending, so there may be no warnings.");
      }
    }
    if (running is null or { App: null })
    {
      if (!session.IsInUse || running is not null && Passed(running.Since, now) < (running.QuickEnds < ManyQuickEnds ? Pause : LongPause)
        || sessions.FindAccount(session.Id) is not { } account || !accounts.ContainsKey(account))
      {
        return;
      }
      // Kept before starting it, so that a failure also has to wait.
      running = _running[session.Id] = running is not null && running.Account.Equals(account, StringComparison.OrdinalIgnoreCase) ? running : new(account);
      running.Since = now;
      running.Sent = null;
      var isNew = memory?.IsWelcomed(account) == false;
      running.App = programs.Start(session.Id, account, isNew);
      if (isNew)
      {
        memory!.SetWelcomed(account);
      }
    }
    var state = accounts[running.Account].State;
    if (running.Sent != state)
    {
      running.App.Send(state);
      running.Sent = state;
    }
  }

  /// <summary>The clock can also be set back.</summary>
  private static TimeSpan Passed(DateTimeOffset since, DateTimeOffset now) => (now - since).Duration();

  private void Report(string problem)
  {
    if (_reported != problem)
    {
      log.LogWarning("{Problem}", problem);
    }
    _reported = problem;
  }
}
