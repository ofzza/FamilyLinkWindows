using FamilyLink.Core;
using FamilyLinkWindows.Messages;
using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows;

/// <summary>
/// The work of the decider: decides from what the reader leaves what the PC does, reports every change, and locks the
/// accounts for which a parent has enabled the rules. What it logs ends up in the event log, which every user of the PC can
/// read, so it only names Windows accounts.
/// </summary>
/// <param name="data">Where the settings and the rules are.</param>
/// <param name="log">Where to report changes.</param>
/// <param name="startedAt">When it was started, from when on the reader has time to report.</param>
/// <param name="sessions">Locks the accounts, or <see langword="null"/> by hand, when it only reports what it would do.</param>
/// <param name="apps">Keeps the child's app running for these accounts, and the parent's app for the parents, or <see langword="null"/> by hand.</param>
/// <param name="usedTime">Counts the time for the daily limit, or <see langword="null"/> by hand, when the limit is only shown.</param>
internal sealed class DeciderLoop(DataDirectory data, ILogger log, DateTimeOffset startedAt, SessionLock? sessions = null, SessionApps? apps = null, UsedTime? usedTime = null)
{
  /// <summary>How often to look whether a child has signed in or ended the app, while nobody has to be locked.</summary>
  private static readonly TimeSpan CheckApps = TimeSpan.FromSeconds(1);

  private readonly LastRules _lastRules = new(data.LastRulesFile);

  /// <summary>The last good settings.</summary>
  private Settings? _settings;
  private Decisions? _decisions;
  private TimeZoneInfo _timeZone = TimeZoneInfo.Utc;

  /// <summary>The last good report of the reader.</summary>
  private RulesReport? _report;

  /// <summary>What was last reported for each account, by its id.</summary>
  private readonly Dictionary<string, string> _reported = new(StringComparer.OrdinalIgnoreCase);

  /// <summary>The names of the accounts that have to be locked now, by their ids.</summary>
  private readonly Dictionary<string, string> _locked = new(StringComparer.OrdinalIgnoreCase);

  /// <summary>The accounts whose rules are enabled, with their names and what applies to them, by their ids.</summary>
  private readonly Dictionary<string, (string Name, IAppState State)> _told = new(StringComparer.OrdinalIgnoreCase);

  /// <summary>The accounts whose time counts at the moment, by their ids.</summary>
  private readonly HashSet<string> _counted = new(StringComparer.OrdinalIgnoreCase);
  private string? _reportedEnabled;
  private bool _isSilent;
  private string? _settingsProblem;
  private string? _reportProblem;

  public async Task RunAsync(TimeProvider time, CancellationToken cancellationToken)
  {
    var last = time.GetTimestamp();
    try
    {
      while (true)
      {
        Look(time.GetUtcNow());
        var timing = _settings?.Timing ?? new();
        var interval = TimeSpan.FromSeconds(timing.DecideEverySeconds);
        var check = _locked.Count > 0 ? TimeSpan.FromMilliseconds(timing.CheckSessionsEveryMilliseconds)
          : apps is not null && _told.Count > 0 ? CheckApps
          : interval;
        check = check < interval ? check : interval;
        // Counted, and not compared with the clock, as that can be changed meanwhile.
        for (var checks = (int)(interval / check); checks > 0; checks--)
        {
          var timestamp = time.GetTimestamp();
          Hold(time.GetUtcNow(), time.GetElapsedTime(last, timestamp));
          last = timestamp;
          await Task.Delay(check, time, cancellationToken);
        }
      }
    }
    finally
    {
      // The program is about to end, for example for an update.
      usedTime?.Save();
    }
  }

  /// <summary>Keeps everybody out who has to be, and the apps running for the others, once.</summary>
  /// <param name="now">The time.</param>
  /// <param name="elapsed">The time since the last call, by a clock that nobody can set.</param>
  internal void Hold(DateTimeOffset now, TimeSpan elapsed = default)
  {
    sessions?.Hold(_locked, now);
    // Afterwards, as locking must not wait for it.
    usedTime?.Count(_counted, elapsed, session => apps?.IsAway(session) == true);
    apps?.Keep(_told, now);
  }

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
    ReportEnabled();
    _locked.Clear();
    _told.Clear();
    _counted.Clear();
    Dictionary<Assignment, ChildState> states = [];
    foreach (var assignment in _settings.Assignments)
    {
      var decision = _decisions.Decide(assignment, _report, now, FindUsage(assignment, now));
      states[assignment] = decision.State;
      if (assignment.Enabled && decision.IsCounted)
      {
        _counted.Add(assignment.Account.Id);
      }
      if (sessions is not null && assignment.Enabled)
      {
        _told[assignment.Account.Id] = (assignment.Account.Name, decision.State with
        {
          Times = _settings.Timing.ToWarningTimes(),
          PauseAfterMinutes = _settings.Timing.PauseAfterMinutes,
        });
        if (!decision.IsAllowed)
        {
          _locked[assignment.Account.Id] = assignment.Account.Name;
        }
      }
      if (_reported.GetValueOrDefault(assignment.Account.Id) != decision.Key)
      {
        _reported[assignment.Account.Id] = decision.Key;
        log.LogInformation("{Account}: {Decision}", assignment.Account.Name, decision.Text);
        usedTime?.Save();
      }
    }
    if (sessions is not null && _settings.Parents is { Count: > 0 } parents)
    {
      var state = ParentStates.Create(_settings, _report, _isSilent, _timeZone, a => states[a]);
      foreach (var parent in parents)
      {
        _told[parent.Id] = (parent.Name, state);
      }
    }
    // One that comes back later is reported again.
    foreach (var gone in _reported.Keys.Where(id => !_settings.Assignments.Any(a => a.Account.Id.Equals(id, StringComparison.OrdinalIgnoreCase))).ToList())
    {
      _reported.Remove(gone);
    }
  }

  /// <summary>
  /// Nothing while a limit from Family Link is not known, as nobody knows then when the day begins. The used time is kept
  /// until it is, and also while the rules are disabled.
  /// </summary>
  private ScreenTimeUsage? FindUsage(Assignment assignment, DateTimeOffset now)
  {
    if (usedTime is null || !assignment.Enabled || _decisions!.FindLimit(assignment, _report?.FindKnown(assignment), now) is not var (day, limit))
    {
      return null;
    }
    return usedTime.Look(assignment.Account.Id, day, limit, now);
  }

  private void LoadSettings()
  {
    var settings = Settings.Load(data.SettingsFile);
    var timeZone = settings.FindTimeZone()
      ?? (settings.Assignments.Count == 0 ? TimeZoneInfo.Utc : throw new SettingsException("The time zone is not set yet. Use --setup."));
    _settings = settings;
    _timeZone = timeZone;
    _decisions = new(settings, timeZone, startedAt, canLock: sessions is not null);
  }

  private void ReportEnabled()
  {
    var names = string.Join(", ", _settings!.Assignments.Where(a => a.Enabled).Select(a => a.Account.Name));
    if (sessions is null || names == _reportedEnabled)
    {
      return;
    }
    _reportedEnabled = names;
    log.LogInformation("{Enabled}", names.Length == 0 ? "The screen time rules are disabled for every account." : $"The screen time rules are enabled for {names}.");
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
    // It is not silent either once nothing comes from Family Link any more.
    else if (_settings!.TakesFromFamilyLink)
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
