using System.ComponentModel;
using FamilyLinkWindows.Messages;
using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows;

/// <summary>An app that was started in a session. Disposing of it ends it.</summary>
internal interface ISessionApp : IDisposable
{
  bool HasEnded { get; }

  /// <summary>Never waits for the app, as a child could stop it on purpose.</summary>
  void Send(IAppState state);

  /// <summary>Whether it reports that nobody is at the PC, which only the child's app does.</summary>
  bool IsAway { get; }
}

/// <summary>The apps that the decider runs.</summary>
internal enum AppKind { Child, Parent }

/// <summary>Starts programs in a session, with the rights of whoever uses it. Everything can fail with a <see cref="Win32Exception"/>.</summary>
internal interface ISessionPrograms
{
  /// <param name="session">Where to start it.</param>
  /// <param name="account">Who has to be signed in there, by the security identifier.</param>
  /// <param name="kind">Which app.</param>
  /// <param name="isNew">Whether the app was never started for this account before.</param>
  ISessionApp Start(int session, string account, AppKind kind, bool isNew);

  /// <summary>
  /// Ends the parent's app wherever it runs, also the window for changes, which a parent has started. Windows cannot
  /// replace the program otherwise.
  /// </summary>
  void EndParentApps();

  /// <summary>Mutes the sound of the PC.</summary>
  /// <param name="session"><inheritdoc cref="Start" path="/param[@name='session']"/></param>
  /// <param name="account"><inheritdoc cref="Start" path="/param[@name='account']"/></param>
  /// <param name="longest">How long to wait for that.</param>
  /// <returns>Whether it worked in that time.</returns>
  bool Mute(int session, string account, TimeSpan longest);
}

/// <summary>
/// Keeps the child's app running for the accounts whose rules are enabled, and the parent's app for the parents, and tells
/// them what applies. Locking never depends on this.
/// </summary>
/// <param name="sessions">The sessions of Windows.</param>
/// <param name="programs">Starts the apps.</param>
/// <param name="log">Where to report problems.</param>
/// <param name="memory">Knows where the child's app was started before, or <see langword="null"/> when that does not matter.</param>
internal sealed class SessionApps(IWindowsSessions sessions, ISessionPrograms programs, ILogger log, UsedTime? memory = null) : IDisposable
{
  private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);
  private static readonly TimeSpan LongPause = TimeSpan.FromMinutes(1);

  /// <summary>An app that ends sooner than this has probably not worked.</summary>
  private static readonly TimeSpan Quick = TimeSpan.FromSeconds(30);
  private const int ManyQuickEnds = 5;

  private sealed class Running(string account, AppKind kind)
  {
    public string Account { get; } = account;
    public AppKind Kind { get; } = kind;
    public ISessionApp? App { get; set; }
    public IAppState? Sent { get; set; }

    /// <summary>When it was started, or has ended.</summary>
    public DateTimeOffset Since { get; set; }
    public int QuickEnds { get; set; }

    /// <summary>The last problem, which is only reported once.</summary>
    public string? Reported { get; set; }
  }

  private readonly Dictionary<int, Running> _running = [];
  private string? _reported;

  private static AppKind KindOf(IAppState state) => state is ParentState ? AppKind.Parent : AppKind.Child;

  private static string NameOf(AppKind kind) => kind == AppKind.Parent ? "The parent's app" : "The child's app";

  /// <summary>Has to be called again and again, as people sign in and end the apps.</summary>
  /// <param name="accounts">The names of the accounts and what to tell them, which also says which app they get, by their security identifiers.</param>
  /// <param name="now">The time, to wait before starting it again.</param>
  public void Keep(IReadOnlyDictionary<string, (string Name, IAppState State)> accounts, DateTimeOffset now)
  {
    if (accounts.Count == 0 && _running.Count == 0)
    {
      return;
    }
    try
    {
      var all = sessions.List();
      foreach (var (id, running) in _running.Where(r => !IsFor(r.Value) || !all.Any(s => s.Id == r.Key)).ToList())
      {
        running.App?.Dispose();
        _running.Remove(id);
      }
      foreach (var session in all)
      {
        Keep(session, accounts, now);
      }
      _reported = null;
    }
    catch (Win32Exception e)
    {
      var problem = $"Nobody knows who is signed in, so no app can be started: {e.Message} (error {e.NativeErrorCode}).";
      if (_reported != problem)
      {
        log.LogWarning("{Problem}", problem);
      }
      _reported = problem;
    }

    bool IsFor(Running running) => accounts.TryGetValue(running.Account, out var account) && KindOf(account.State) == running.Kind;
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
    programs.EndParentApps();
  }

  private void Keep(WindowsSession session, IReadOnlyDictionary<string, (string Name, IAppState State)> accounts, DateTimeOffset now)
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
        Report(running, $"{NameOf(running.Kind)} of {accounts[running.Account].Name} keeps ending{(running.Kind == AppKind.Child ? ", so there may be no warnings" : "")}.");
      }
    }
    if (running is null or { App: null })
    {
      if (!session.IsInUse || running is not null && Passed(running.Since, now) < (running.QuickEnds < ManyQuickEnds ? Pause : LongPause)
        || sessions.FindAccount(session.Id) is not { } account || !accounts.TryGetValue(account, out var wanted))
      {
        return;
      }
      // Kept before starting it, so that a failure also has to wait.
      var kind = KindOf(wanted.State);
      running = _running[session.Id] = running is not null && running.Account.Equals(account, StringComparison.OrdinalIgnoreCase) && running.Kind == kind ? running : new(account, kind);
      running.Since = now;
      running.Sent = null;
      var isNew = kind == AppKind.Child && memory?.IsWelcomed(account) == false;
      try
      {
        running.App = programs.Start(session.Id, account, kind, isNew);
      }
      catch (Win32Exception e)
      {
        // The apps of others still have to be started.
        Report(running, $"{NameOf(kind)} of {wanted.Name} cannot be started: {e.Message} (error {e.NativeErrorCode}).");
        return;
      }
      if (isNew)
      {
        memory!.SetWelcomed(account);
      }
    }
    var state = accounts[running.Account].State;
    if (!state.Equals(running.Sent))
    {
      running.App.Send(state);
      running.Sent = state;
    }
  }

  /// <summary>The clock can also be set back.</summary>
  private static TimeSpan Passed(DateTimeOffset since, DateTimeOffset now) => (now - since).Duration();

  private void Report(Running running, string problem)
  {
    if (running.Reported != problem)
    {
      log.LogWarning("{Problem}", problem);
    }
    running.Reported = problem;
  }
}
