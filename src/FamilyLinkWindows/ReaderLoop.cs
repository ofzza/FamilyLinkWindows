using FamilyLink.Core;
using FamilyLink.Reader;
using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows;

/// <summary>
/// The work of the reader: reads the family and the rules every few minutes, and leaves them in files. It decides nothing.
/// What it logs ends up in the event log, which every user of the PC can read, so it names nobody.
/// </summary>
/// <param name="settings">Whom to follow.</param>
/// <param name="reader">Reads Family Link.</param>
/// <param name="lastRules">Where the rules go, with a sign of life after every attempt.</param>
/// <param name="family">Where the children and their devices go.</param>
/// <param name="log">Where to report changes.</param>
internal sealed class ReaderLoop(Settings settings, IFamilyLinkReader reader, LastRules lastRules, FamilyFile family, ILogger log)
{
  /// <summary>The family rarely changes, and reading it asks Google for more than the rules.</summary>
  private static readonly TimeSpan FamilyInterval = TimeSpan.FromDays(1);

  /// <exception cref="SettingsException">The settings are not complete.</exception>
  private readonly RulesTracker _rules = new(settings, reader, settings.FindTimeZone()
    ?? (settings.Assignments.Count == 0 ? TimeZoneInfo.Utc : throw new SettingsException("The time zone is not set yet. Use --setup.")));

  private DateTimeOffset? _familyReadAt;

  /// <summary>What was last reported about reading, or <see langword="null"/> before the first read.</summary>
  private string? _reported;

  private bool _cannotSave;

  /// <summary>
  /// Reads for as long as the program runs. Before a parent has signed in, and after one has stopped using Family Link, it
  /// rests: it opens no browser, and keeps nothing about the family.
  /// </summary>
  /// <param name="settings">Whether to read, and whom to follow.</param>
  /// <param name="open">Makes what reads Family Link. Only called when it is used.</param>
  /// <param name="lastRules">Where the rules go.</param>
  /// <param name="family">Where the children and their devices go.</param>
  /// <param name="log">Where to report changes.</param>
  /// <param name="time">The clock.</param>
  /// <param name="cancellationToken">Ends it.</param>
  public static async Task RunAsync(Settings settings, Func<IFamilyLinkReader> open, LastRules lastRules, FamilyFile family, ILogger log, TimeProvider time, CancellationToken cancellationToken)
  {
    if (!settings.UseFamilyLink)
    {
      log.LogInformation("Family Link is not used, so there is nothing to read.");
      try
      {
        family.Delete();
        lastRules.Save(new Dictionary<Assignment, KnownRules>(), new(time.GetUtcNow(), null, new Dictionary<Assignment, ReadFailure>()));
      }
      catch (Exception e) when (e is SettingsException or IOException or UnauthorizedAccessException)
      {
        log.LogError("What was read before cannot be deleted: {Problem}", e.Message);
      }
      // Changing that starts the reader again.
      await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }
    await using var reader = open();
    await new ReaderLoop(settings, reader, lastRules, family, log).RunAsync(time, cancellationToken);
  }

  public async Task RunAsync(TimeProvider time, CancellationToken cancellationToken)
  {
    Load();
    while (true)
    {
      await Task.Delay(await ReadAsync(time, cancellationToken), time, cancellationToken);
    }
  }

  /// <summary>Continues with what was known before the program was started.</summary>
  internal void Load()
  {
    try
    {
      var report = lastRules.Read();
      foreach (var assignment in settings.Assignments)
      {
        if (report?.FindKnown(assignment) is { } known)
        {
          _rules.Known[assignment] = known;
        }
      }
    }
    catch (SettingsException e)
    {
      log.LogWarning("{Problem} They are read again.", e.Message);
    }
  }

  /// <summary>Reads once.</summary>
  /// <returns>How long to wait until the next read.</returns>
  internal async Task<TimeSpan> ReadAsync(TimeProvider time, CancellationToken cancellationToken)
  {
    var now = time.GetUtcNow();
    await _rules.ReadAsync(now, cancellationToken);
    ReadFailure? general = null;
    // With a problem that is known already, asking for more only fails again.
    if (_rules.Failures.Values.All(f => f.Problem is null) && !(now - _familyReadAt < FamilyInterval))
    {
      try
      {
        var children = await reader.ListChildrenAsync(cancellationToken);
        Save(() => family.Save(children));
        _familyReadAt = now;
      }
      catch (FamilyLinkException e)
      {
        general = ReadFailure.From(e);
      }
    }
    Save(() => lastRules.Save(_rules.Known, new(time.GetUtcNow(), general, _rules.Failures)));
    Report([.. _rules.Failures.Values, .. general is null ? (ReadFailure[])[] : [general]]);
    // The rules matter more than the family, which can wait for the next read.
    var works = _rules.Failures.Count == 0 && (general is null || settings.Assignments.Count > 0);
    return TimeSpan.FromMinutes(works ? settings.ReadEveryMinutes : RulesTracker.RetryMinutes);
  }

  /// <summary>Only what kind of problem there is counts as a change, as the details can differ at every attempt.</summary>
  private void Report(IReadOnlyList<ReadFailure> failures)
  {
    var state = string.Join(",", failures.Select(f => f.Problem?.ToString() ?? "DeviceIsGone").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    if (state == _reported)
    {
      return;
    }
    _reported = state;
    if (failures.Count > 0)
    {
      log.LogWarning("Family Link cannot be read. {Problems}", string.Join(" ", failures.Select(f => f.Advice).Distinct(StringComparer.Ordinal)));
    }
    else
    {
      log.LogInformation("Reading Family Link works.{Hint}", settings.Assignments.Count == 0 ? " No Windows account is set up yet. Use --setup." : "");
    }
  }

  /// <summary>Not being able to save must not end the reader. It is tried again after the next read.</summary>
  private void Save(Action save)
  {
    try
    {
      save();
      _cannotSave = false;
    }
    catch (SettingsException e)
    {
      if (!_cannotSave)
      {
        log.LogError("{Problem}", e.Message);
      }
      _cannotSave = true;
    }
  }
}
