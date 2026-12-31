using System.ComponentModel;
using System.Text.Json;
using FamilyLink.Core;
using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows;

/// <summary>What the decider has to remember about one Windows account.</summary>
/// <param name="AccountId">The security identifier.</param>
/// <param name="Day">The day that the used time belongs to. It begins at the hour that Family Link names.</param>
/// <param name="UsedSeconds">How long the account was in use since then.</param>
/// <param name="LimitReachedAt">When that was as much as the daily limit, as a parent can only lift one that was reached.</param>
/// <param name="IsWelcomed">Whether the child's app was started there before, which shows a first notification then.</param>
internal sealed record AccountMemory(string AccountId, DateOnly Day, double UsedSeconds, DateTimeOffset? LimitReachedAt, bool IsWelcomed)
{
  /// <summary>Nothing is used yet on another day.</summary>
  public ScreenTimeUsage On(DateOnly day) => day == Day ? new(TimeSpan.FromSeconds(UsedSeconds), LimitReachedAt) : new(TimeSpan.Zero);
}

/// <summary>Keeps what the decider has to remember in a file, which a child cannot open.</summary>
internal sealed class DeciderFile(string path)
{
  private const int CurrentVersion = 1;

  private sealed record Saved(int Version, IReadOnlyList<AccountMemory> Accounts);

  /// <returns>What was saved, which is nothing when there is no file yet.</returns>
  /// <exception cref="SettingsException">The file cannot be used.</exception>
  public IReadOnlyList<AccountMemory> Read()
  {
    try
    {
      if (!File.Exists(path))
      {
        return [];
      }
      var saved = JsonSerializer.Deserialize<Saved>(Settings.ReadFile(path), Settings.Format);
      return saved?.Version == CurrentVersion ? saved.Accounts : throw new JsonException("it is from another version of this program.");
    }
    catch (Exception e) when (e is JsonException or NotSupportedException or IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The used time in {path} cannot be read: {e.Message}", e);
    }
  }

  /// <summary>For <c>--setup</c>, which only shows it.</summary>
  public ScreenTimeUsage Find(string accountId, DateOnly day) => TryFind(accountId)?.On(day) ?? new(TimeSpan.Zero);

  /// <summary>Whether the child's app has run in the account before. Not when that is unknown.</summary>
  public bool IsWelcomed(string accountId) => TryFind(accountId)?.IsWelcomed == true;

  private AccountMemory? TryFind(string accountId)
  {
    try
    {
      return Read().FirstOrDefault(a => a.AccountId.Equals(accountId, StringComparison.OrdinalIgnoreCase));
    }
    catch (SettingsException)
    {
      return null;
    }
  }

  /// <exception cref="SettingsException">The file cannot be written.</exception>
  public void Save(IReadOnlyCollection<AccountMemory> accounts)
  {
    try
    {
      Settings.WriteFile(path, new Saved(CurrentVersion, [.. accounts]));
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The used time cannot be saved in {path}: {e.Message}", e);
    }
  }
}

/// <summary>
/// Counts how long each Windows account is in use. Whatever goes wrong here must not stop the locking, so problems are
/// only reported.
/// </summary>
internal sealed class UsedTime
{
  /// <summary>Longer than any time between two looks. After standby, for example, nobody knows what was used.</summary>
  private static readonly TimeSpan LongestGap = TimeSpan.FromMinutes(2);

  /// <summary>What a power cut can give back at most.</summary>
  private static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(1);

  private readonly IWindowsSessions _sessions;
  private readonly DeciderFile _file;
  private readonly ILogger _log;
  private readonly Dictionary<string, AccountMemory> _accounts = new(StringComparer.OrdinalIgnoreCase);
  private HashSet<string> _inUse = new(StringComparer.OrdinalIgnoreCase);
  private TimeSpan _sinceSaved;
  private bool _isChanged;
  private string? _reported;

  public UsedTime(IWindowsSessions sessions, DeciderFile file, ILogger log)
  {
    (_sessions, _file, _log) = (sessions, file, log);
    try
    {
      foreach (var account in file.Read())
      {
        _accounts[account.AccountId] = account;
      }
    }
    catch (SettingsException e)
    {
      Report($"{e.Message} The time on this PC is counted from zero again.");
    }
  }

  /// <summary>How much is used today. Notes when that reaches the limit, and forgets it when a parent raises the limit.</summary>
  /// <param name="accountId">The security identifier.</param>
  /// <param name="day">The day of the limit.</param>
  /// <param name="limit">The daily limit, or <see langword="null"/> when there is none.</param>
  /// <param name="now">The time.</param>
  public ScreenTimeUsage Look(string accountId, DateOnly day, TimeSpan? limit, DateTimeOffset now)
  {
    var old = Get(accountId);
    var usage = old.On(day);
    DateTimeOffset? reachedAt = usage.Used >= limit ? usage.LimitReachedAt ?? now : null;
    var changed = old with { Day = day, UsedSeconds = usage.Used.TotalSeconds, LimitReachedAt = reachedAt };
    if (changed != old)
    {
      _accounts[accountId] = changed;
      _isChanged = true;
      if (reachedAt != old.LimitReachedAt)
      {
        Save();
      }
    }
    return new(usage.Used, reachedAt);
  }

  /// <summary>Has to be called every few seconds.</summary>
  /// <param name="accounts">The accounts whose time counts at the moment, by their security identifiers.</param>
  /// <param name="elapsed">The time since the last call, by a clock that nobody can set.</param>
  /// <param name="isAway">Whether nobody is at the PC in a session, which pauses the count.</param>
  public void Count(IReadOnlySet<string> accounts, TimeSpan elapsed, Func<int, bool> isAway)
  {
    HashSet<string> inUse = new(StringComparer.OrdinalIgnoreCase);
    try
    {
      // An account can be signed in more than once, and still only counts once.
      inUse.UnionWith(_sessions.List().Where(s => s.IsInUse && !isAway(s.Id)).Select(s => _sessions.FindAccount(s.Id)).OfType<string>());
    }
    catch (Win32Exception e)
    {
      Report($"The time on this PC cannot be counted: {e.Message} (error {e.NativeErrorCode}).");
    }
    // Only what was in use both times, so that a sign-in does not count the time before it.
    foreach (var id in inUse.Where(id => elapsed <= LongestGap && _inUse.Contains(id) && accounts.Contains(id)))
    {
      var account = Get(id);
      _accounts[id] = account with { UsedSeconds = account.UsedSeconds + elapsed.TotalSeconds };
      _isChanged = true;
    }
    _inUse = inUse;
    _sinceSaved += elapsed;
    if (_sinceSaved >= SaveEvery)
    {
      Save();
    }
  }

  public bool IsWelcomed(string accountId) => Get(accountId).IsWelcomed;

  public void SetWelcomed(string accountId)
  {
    _accounts[accountId] = Get(accountId) with { IsWelcomed = true };
    _isChanged = true;
    Save();
  }

  /// <summary>Also has to be called at the end.</summary>
  public void Save()
  {
    _sinceSaved = TimeSpan.Zero;
    if (!_isChanged)
    {
      return;
    }
    try
    {
      _file.Save(_accounts.Values);
      _isChanged = false;
    }
    catch (SettingsException e)
    {
      Report(e.Message);
    }
  }

  private AccountMemory Get(string accountId) => _accounts.GetValueOrDefault(accountId) ?? new(accountId, default, 0, null, false);

  private void Report(string problem)
  {
    if (_reported != problem)
    {
      _log.LogWarning("{Problem}", problem);
    }
    _reported = problem;
  }
}
