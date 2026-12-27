using System.Globalization;
using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>Reads the rules every few minutes, and shows what the PC would do. It locks nothing.</summary>
internal sealed class DryRun(Settings settings, IFamilyLinkReader reader, TimeZoneInfo timeZone, TextWriter output)
{
  private readonly DecisionText _text = new(new ScreenTimePolicy(timeZone), timeZone);

  /// <summary>The rules of each assignment, as last read. Those that could not be read are missing.</summary>
  private readonly Dictionary<Assignment, ScreenTimeRules> _rules = [];

  /// <summary>When what was shown stops being right, if no rule changes.</summary>
  private DateTimeOffset? _until;

  public async Task RunAsync(TimeProvider time, CancellationToken cancellationToken)
  {
    output.WriteLine($"Dry run: nothing is locked. The rules are read every {settings.ReadEveryMinutes} minutes. Press Ctrl+C to stop.");
    while (true)
    {
      await ReadAsync(time.GetUtcNow(), cancellationToken);
      var nextRead = time.GetUtcNow().AddMinutes(settings.ReadEveryMinutes);
      // What applies can change between two reads, for example when bedtime starts.
      while (_until < nextRead)
      {
        await WaitUntilAsync(_until.Value);
        Show(time.GetUtcNow());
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

  /// <summary>Reads the rules once, and shows what applies to each assignment, or why that is not known.</summary>
  internal async Task ReadAsync(DateTimeOffset now, CancellationToken cancellationToken)
  {
    _rules.Clear();
    foreach (var child in settings.Assignments.GroupBy(a => a.Child.Id, StringComparer.Ordinal))
    {
      try
      {
        var devices = await reader.ReadRulesAsync(child.Key, now, cancellationToken);
        foreach (var assignment in child)
        {
          if (devices.TryGetValue(assignment.FollowedDevice.Id, out var rules))
          {
            _rules[assignment] = assignment.Enforce.Limit(rules);
          }
          else
          {
            Write(now, assignment, "the rules cannot be read: Family Link does not list this device any more. Choose another one with --setup.");
          }
        }
      }
      catch (FamilyLinkException e)
      {
        var advice = e.Problem == ReadProblem.SignedOut ? " Sign in with --setup." : "";
        foreach (var assignment in child)
        {
          Write(now, assignment, $"the rules cannot be read: {e.Message}{advice}");
        }
      }
    }
    Show(now);
  }

  internal void Show(DateTimeOffset now)
  {
    _until = null;
    foreach (var assignment in settings.Assignments)
    {
      if (_rules.TryGetValue(assignment, out var rules))
      {
        var (text, until) = _text.Describe(rules, now);
        Write(now, assignment, $"{text}.");
        _until = until is null || _until < until ? _until : until;
      }
    }
  }

  private void Write(DateTimeOffset now, Assignment assignment, string text) =>
    output.WriteLine($"{TimeZoneInfo.ConvertTime(now, timeZone).ToString("HH:mm", CultureInfo.InvariantCulture)}  {assignment.Account.Name} follows {assignment.FollowedDevice.Name}: {text}");
}
