using System.Text.Json.Serialization;
using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>Why the rules could not be read. It contains nothing from Google's answer, so it can be saved and shown.</summary>
/// <param name="Problem">The kind of problem, or <see langword="null"/> when Family Link does not list the followed device any more.</param>
/// <param name="Message">What to tell the parent.</param>
internal sealed record ReadFailure(ReadProblem? Problem, string Message)
{
  public static ReadFailure DeviceIsGone { get; } = new(null, "Family Link does not list this device any more. Choose another one with --setup.");

  public static ReadFailure From(FamilyLinkException e) => new(e.Problem, e.Message);

  /// <summary>Whether it only works again once a parent does something.</summary>
  [JsonIgnore]
  public bool NeedsParent => Problem != ReadProblem.Unreachable;

  /// <summary>The message, with what to do about it.</summary>
  [JsonIgnore]
  public string Advice => Problem == ReadProblem.SignedOut ? $"{Message} Sign in with --setup." : Message;
}

/// <summary>
/// Reads the rules of every device that an account follows, and keeps the last known ones when that fails. Used by the reader, and by
/// <c>--setup</c> to show what a change does.
/// </summary>
/// <param name="settings">Whom to follow.</param>
/// <param name="reader">Reads Family Link.</param>
/// <param name="timeZone">The time zone that the hours apply in.</param>
internal sealed class RulesTracker(Settings settings, IFamilyLinkReader reader, TimeZoneInfo timeZone)
{
  /// <summary>How soon to try again when the rules could not be read, such as when a laptop has just woken up.</summary>
  public const int RetryMinutes = 1;

  private readonly Dictionary<Assignment, ReadFailure> _failures = [];

  /// <summary>The last known rules of each assignment. Missing when they were never read.</summary>
  public Dictionary<Assignment, KnownRules> Known { get; } = [];

  /// <summary>What went wrong at the last read.</summary>
  public IReadOnlyDictionary<Assignment, ReadFailure> Failures => _failures;

  public async Task ReadAsync(DateTimeOffset now, CancellationToken cancellationToken)
  {
    _failures.Clear();
    foreach (var child in settings.Assignments.Where(a => a.Follows is not null).GroupBy(a => a.Follows!.Child.Id, StringComparer.Ordinal))
    {
      try
      {
        var devices = await reader.ReadRulesAsync(child.Key, now, timeZone, cancellationToken);
        foreach (var assignment in child)
        {
          if (devices.TryGetValue(assignment.Follows!.Device.Id, out var rules))
          {
            Known[assignment] = new(rules, now);
          }
          else
          {
            Fail(assignment, ReadFailure.DeviceIsGone);
          }
        }
      }
      catch (FamilyLinkException e)
      {
        foreach (var assignment in child)
        {
          Fail(assignment, ReadFailure.From(e));
        }
      }
    }

    void Fail(Assignment assignment, ReadFailure failure)
    {
      _failures[assignment] = failure;
      if (Known.TryGetValue(assignment, out var known))
      {
        Known[assignment] = known.Failed(now, failure.NeedsParent);
      }
    }
  }
}
