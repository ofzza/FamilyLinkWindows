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
/// <param name="apps">Keeps the child's app running for these accounts, or <see langword="null"/> by hand.</param>
/// <param name="usedTime">Counts the time for the daily limit, or <see langword="null"/> by hand, when the limit is only shown.</param>
internal sealed class DeciderLoop(DataDirectory data, ILogger log, DateTimeOffset startedAt, SessionLock? sessions = null, ChildApps? apps = null, UsedTime? usedTime = null)
{
  /// <summary>How often to look whether a child has signed in or ended the app, while nobody has to be locked.</summary>
  private static readonly TimeSpan CheckApps = TimeSpan.FromSeconds(1);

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

  /// <summary>The accounts whose rules are enabled, with their names and what applies to them, by their ids.</summary>
  private readonly Dictionary<string, (string Name, ChildState State)> _children = new(StringComparer.OrdinalIgnoreCase);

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
          : apps is not null && _children.Count > 0 ? CheckApps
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

  /// <summary>Keeps everybody out who has to be, and the child's app running for the others, once.</summary>
  /// <param name="now">The time.</param>
  /// <param name="elapsed">The time since the last call, by a clock that nobody can set.</param>
  internal void Hold(DateTimeOffset now, TimeSpan elapsed = default)
  {
    sessions?.Hold(_locked, now);
    // Afterwards, as locking must not wait for it.
    usedTime?.Count(_counted, elapsed, session => apps?.IsAway(session) == true);
    apps?.Keep(_children, now);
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
    _children.Clear();
    _counted.Clear();
    foreach (var assignment in _settings.Assignments)
    {
      var decision = _decisions.Decide(assignment, _report, now, FindUsage(assignment, now));
      if (assignment.Enabled && decision.IsCounted)
      {
        _counted.Add(assignment.Account.Id);
      }
      if (sessions is not null && assignment.Enabled)
      {
        _children[assignment.Account.Id] = (assignment.Account.Name, decision.State with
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
    // One that comes back later is reported again.
    foreach (var gone in _reported.Keys.Where(id => !_settings.Assignments.Any(a => a.Account.Id.Equals(id, StringComparison.OrdinalIgnoreCase))).ToList())
    {
      _reported.Remove(gone);
    }
  }

  /// <summary>
  /// Nothing without rules, as nobody knows then when the day begins. The used time is kept until they are back, and also
  /// while they are disabled.
  /// </summary>
  private ScreenTimeUsage? FindUsage(Assignment assignment, DateTimeOffset now)
  {
    if (usedTime is null || !assignment.Enabled || _report?.FindKnown(assignment) is not { } known)
    {
      return null;
    }
    var (day, limit) = _decisions!.FindLimit(assignment, known, now);
    return usedTime.Look(assignment.Account.Id, day, limit, now);
  }

  private void LoadSettings()
  {
    var settings = Settings.Load(data.SettingsFile);
    var timeZone = settings.FindTimeZone()
      ?? (settings.Assignments.Count == 0 ? TimeZoneInfo.Utc : throw new SettingsException("The time zone is not set yet. Use --setup."));
    _settings = settings;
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
