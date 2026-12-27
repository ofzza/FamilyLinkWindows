using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>
/// Reads the rules every few minutes, and shows what the PC would do. It locks nothing. When the rules cannot be read, the
/// last known ones apply until the grace period ends.
/// </summary>
/// <param name="settings">Whom to follow, and how.</param>
/// <param name="reader">Reads Family Link.</param>
/// <param name="timeZone">The time zone that the hours apply in.</param>
/// <param name="output">Where to show it.</param>
/// <param name="lastRules">Keeps the last known rules, or <see langword="null"/> to forget them at the end.</param>
internal sealed class DryRun(Settings settings, IFamilyLinkReader reader, TimeZoneInfo timeZone, TextWriter output, LastRules? lastRules = null)
{
  private readonly DecisionText _text = new(new ScreenTimePolicy(timeZone), settings.GracePeriod.ToPeriods(), timeZone);
  private readonly GracePeriods _periods = settings.GracePeriod.ToPeriods();

  private readonly RulesTracker _rules = new(settings, reader, timeZone);

  /// <summary>What was last shown.</summary>
  private readonly Dictionary<Assignment, string> _shown = [];

  /// <summary>When what was shown stops being right, if no rule changes.</summary>
  private DateTimeOffset? _until;

  public async Task RunAsync(TimeProvider time, CancellationToken cancellationToken)
  {
    output.WriteLine($"Dry run: nothing is locked. The rules are read every {settings.ReadEveryMinutes} minutes. Press Ctrl+C to stop.");
    Load();
    while (true)
    {
      await ReadAsync(time.GetUtcNow(), cancellationToken);
      var nextRead = time.GetUtcNow().AddMinutes(_rules.Failures.Count > 0 ? RulesTracker.RetryMinutes : settings.ReadEveryMinutes);
      // What applies can change between two reads, for example when bedtime starts.
      while (_until < nextRead)
      {
        await WaitUntilAsync(_until.Value);
        Show(time.GetUtcNow(), onlyChanges: true);
      }
      await WaitUntilAsync(nextRead);
    }

    async Task WaitUntilAsync(DateTimeOffset moment)
    {
      // Timers can be a little early, which would show the same thing again.
      while (moment - time.GetUtcNow() is var left && left > TimeSpan.Zero)
      {
        await Task.Delay(left + TimeSpan.FromMilliseconds(1), time, cancellationToken);
      }
    }
  }

  /// <summary>Reads the rules once, and shows what applies to each assignment.</summary>
  internal async Task ReadAsync(DateTimeOffset now, CancellationToken cancellationToken)
  {
    await _rules.ReadAsync(now, cancellationToken);
    Save();
    // It tries again every minute then, which is not worth showing every time.
    Show(now, onlyChanges: _rules.Failures.Count > 0);
  }

  private void Load()
  {
    try
    {
      _rules.Known = lastRules?.Load(settings.Assignments) ?? [];
    }
    catch (SettingsException e)
    {
      output.WriteLine($"{e.Message} They are read again.");
    }
  }

  private void Save()
  {
    try
    {
      lastRules?.Save(_rules.Known);
    }
    // They still apply for as long as the program runs, and saving is tried again after the next read.
    catch (SettingsException e)
    {
      output.WriteLine(e.Message);
    }
  }

  private void Show(DateTimeOffset now, bool onlyChanges)
  {
    _until = null;
    foreach (var assignment in settings.Assignments)
    {
      var text = Describe(assignment, now);
      if (onlyChanges && _shown.GetValueOrDefault(assignment) == text)
      {
        continue;
      }
      _shown[assignment] = text;
      output.WriteLine($"{_text.Clock(now, now)}  {assignment.Account.Name} follows {assignment.FollowedDevice.Name}: {text}");
    }
  }

  private string Describe(Assignment assignment, DateTimeOffset now)
  {
    var problem = _rules.Failures.GetValueOrDefault(assignment)?.Advice;
    if (!_rules.Known.TryGetValue(assignment, out var known))
    {
      return $"nothing is restricted, as the rules were never read. {problem}";
    }
    var (text, until) = _text.Describe(known with { Rules = assignment.Enforce.Limit(known.Rules) }, now);
    _until = until is null || _until < until ? _until : until;
    if (problem is null)
    {
      return $"{text}.";
    }
    var end = known.GraceEnds(_periods);
    var grace = end is null ? "They apply without a time limit"
      : end > now ? $"They apply until {_text.Clock(end.Value, now)}, then it would lock"
      : $"They applied until {_text.Clock(end.Value, now)}";
    return $"{text}.{Environment.NewLine}       {problem} The last known rules are from {_text.Clock(known.ReadAt, now)}. {grace}.";
  }
}
