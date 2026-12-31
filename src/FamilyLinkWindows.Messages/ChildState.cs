using System.Text.Json;
using System.Text.Json.Serialization;

namespace FamilyLinkWindows.Messages;

/// <summary>Why the PC is locked, or will be.</summary>
public enum LockReason
{
  /// <summary>A parent has locked it in Family Link.</summary>
  Parent,
  Bedtime,
  SchoolTime,

  /// <summary>The time for today is used up.</summary>
  DailyLimit,

  /// <summary>The rules could not be read for too long.</summary>
  RulesTooOld,
}

/// <summary>
/// What the decider tells the child's app. It names no child, device or account, and all times are in the time zone of the
/// rules, as a child can change the one of Windows.
/// </summary>
/// <param name="IsAllowed">Whether the PC can be used now.</param>
/// <param name="LocksAt">When it locks, as far as that is known, or <see langword="null"/>.</param>
/// <param name="Reason">Why it is locked, or will be at that time.</param>
/// <param name="FailingSince">Since when the rules cannot be read, or <see langword="null"/> when that works.</param>
/// <param name="GraceEnds">When it locks because of that, or <see langword="null"/> when it never does.</param>
public sealed record ChildState(bool IsAllowed, DateTimeOffset? LocksAt, LockReason? Reason, DateTimeOffset? FailingSince, DateTimeOffset? GraceEnds)
{
  /// <summary>How many minutes of the daily limit are left today, or <see langword="null"/> when none applies.</summary>
  public int? MinutesLeft { get; init; }

  /// <summary>When the bonus time that is running now ends, or <see langword="null"/> without any. Until then, none of the daily limit is used.</summary>
  public DateTimeOffset? BonusEnds { get; init; }

  /// <summary>When the extra time that a parent has given on the PC ends, or <see langword="null"/> without any. Nothing locks until then.</summary>
  public DateTimeOffset? ExtraEnds { get; init; }

  /// <summary>After how many minutes without a sign of somebody the app reports that nobody is there, or <see langword="null"/> for never.</summary>
  public int? PauseAfterMinutes { get; init; }

  public WarningTimes Times { get; init; } = WarningTimes.Default;

  private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
  {
    Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true,
  };

  /// <summary>One line of text, for the connection between both programs.</summary>
  public string ToLine() => JsonSerializer.Serialize(this, Format);

  /// <exception cref="JsonException">It is something else.</exception>
  public static ChildState Parse(string line) => JsonSerializer.Deserialize<ChildState>(line, Format) ?? throw new JsonException("The message is empty.");
}
