using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows;

/// <summary>
/// The work of the decider: decides from what the reader leaves what the PC does, reports every change, and locks the
/// accounts for which a parent has switched that on. It writes no files. What it logs ends up in the event log, which every user of the PC can read, so it only
/// names Windows accounts.
/// </summary>
/// <param name="data">Where the settings and the rules are.</param>
/// <param name="log">Where to report changes.</param>
/// <param name="startedAt">When it was started, from when on the reader has time to report.</param>
/// <param name="sessions">Locks the accounts, or <see langword="null"/> by hand, when it only reports what it would do.</param>
internal sealed class DeciderLoop(DataDirectory data, ILogger log, DateTimeOffset startedAt, SessionLock? sessions = null)
{
  private readonly LastRules _lastRules = new(data.LastRulesFile);

  /// <summary>The last good settings.</summary>
  private Settings? _settings;
  private Decisions? _decisions;

  /// <summary>The last good report of the reader.</summary>
  private RulesReport? _report;

  /// <summary>What was last reported for each account, by its id.</summary>
  private readonly Dictionary<string, string> _reported = new(StringComparer.OrdinalIgnoreCase);

  /// <summary>The names of the accounts that have to be locked now, by their ids.</summary>
  private readonly Dictionary<string, string> _locked = new(StringComparer.OrdinalIgnoreCase);
  private string? _reportedLocking;
  private bool _isSilent;
  private string? _settingsProblem;
  private string? _reportProblem;

  public async Task RunAsync(TimeProvider time, CancellationToken cancellationToken)
  {
    while (true)
    {
      Look(time.GetUtcNow());
      var timing = _settings?.Timing ?? new();
      var interval = TimeSpan.FromSeconds(timing.DecideEverySeconds);
      if (_locked.Count == 0)
      {
        await Task.Delay(interval, time, cancellationToken);
        continue;
      }
      var check = TimeSpan.FromMilliseconds(timing.CheckSessionsEveryMilliseconds);
      check = check < interval ? check : interval;
      // Counted, and not compared with the clock, as that can be changed meanwhile.
      for (var checks = (int)(interval / check); checks > 0; checks--)
      {
        Hold(time.GetUtcNow());
        await Task.Delay(check, time, cancellationToken);
      }
    }
  }

  /// <summary>Keeps everybody out who has to be, once.</summary>
  internal void Hold(DateTimeOffset now) => sessions?.Hold(_locked, now);

  /// <summary>Looks at the files, and decides once.</summary>
  internal void Look(DateTimeOffset now)
  {
    Try(ref _settingsProblem, LoadSettings);
    Try(ref _reportProblem, () => _report = _lastRules.Read() is { } report ? report.KeepFrom(_report) : _report);
    if (_settings is null || _decisions is null)
    {
      return;
    }
    ReportSilence(now);
    ReportLocking();
    _locked.Clear();
    foreach (var assignment in _settings.Assignments)
    {
      var decision = _decisions.Decide(assignment, _report, now);
      if (sessions is not null && assignment.Lock && !decision.IsAllowed)
      {
        _locked[assignment.Account.Id] = assignment.Account.Name;
      }
      if (_reported.GetValueOrDefault(assignment.Account.Id) != decision.Key)
      {
        _reported[assignment.Account.Id] = decision.Key;
        log.LogInformation("{Account}: {Decision}", assignment.Account.Name, decision.Text);
      }
    }
    // One that comes back later is reported again.
    foreach (var gone in _reported.Keys.Where(id => !_settings.Assignments.Any(a => a.Account.Id.Equals(id, StringComparison.OrdinalIgnoreCase))).ToList())
    {
      _reported.Remove(gone);
    }
  }

  private void LoadSettings()
  {
    var settings = Settings.Load(data.SettingsFile);
    var timeZone = settings.FindTimeZone()
      ?? (settings.Assignments.Count == 0 ? TimeZoneInfo.Utc : throw new SettingsException("The time zone is not set yet. Use --setup."));
    _settings = settings;
    _decisions = new(settings, timeZone, startedAt, canLock: sessions is not null);
  }

  private void ReportLocking()
  {
    var names = string.Join(", ", _settings!.Assignments.Where(a => a.Lock).Select(a => a.Account.Name));
    if (sessions is null || names == _reportedLocking)
    {
      return;
    }
    _reportedLocking = names;
    log.LogInformation("{Locking}", names.Length == 0 ? "Locking is off for every account." : $"Locking is on for {names}.");
  }

  private void ReportSilence(DateTimeOffset now)
  {
    var isSilent = _decisions!.IsSilent(_report, now);
    if (isSilent == _isSilent)
    {
      return;
    }
    _isSilent = isSilent;
    if (isSilent)
    {
      log.LogWarning("The reader has not reported for too long. It may have stopped.");
    }
    else
    {
      log.LogInformation("The reader reports again.");
    }
  }

  /// <summary>What was good before stays in use when a file cannot be used. That is only reported once.</summary>
  private void Try(ref string? reported, Action load)
  {
    try
    {
      load();
      reported = null;
    }
    catch (SettingsException e)
    {
      if (reported != e.Message)
      {
        log.LogError("{Problem}", e.Message);
      }
      reported = e.Message;
    }
  }
}
