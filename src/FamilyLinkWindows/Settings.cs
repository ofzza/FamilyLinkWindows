using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>The settings cannot be used. The message says what is wrong, for the parent to read.</summary>
internal sealed class SettingsException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>Something with an id that stays the same, and the name it had when it was chosen.</summary>
internal sealed record Named(string Id, string Name);

/// <summary>Which kinds of restrictions the PC applies.</summary>
internal sealed record Enforcement
{
  public bool ParentLock { get; init; } = true;
  public bool Bedtime { get; init; } = true;
  /// <summary>Off, as a PC is often needed for school.</summary>
  public bool SchoolTime { get; init; }
  public bool DailyLimit { get; init; } = true;

  /// <summary>Leaves out the rules that the PC does not apply.</summary>
  public ScreenTimeRules Limit(ScreenTimeRules rules)
  {
    bool Applies(ScheduleKind kind) => kind == ScheduleKind.Bedtime ? Bedtime : SchoolTime;
    return rules with
    {
      BedtimeOn = rules.BedtimeOn && Bedtime,
      SchoolTimeOn = rules.SchoolTimeOn && SchoolTime,
      Windows = [.. rules.Windows.Where(w => Applies(w.Kind))],
      // A change for one day can switch a schedule on by itself.
      ScheduleChanges = [.. rules.ScheduleChanges.Where(c => Applies(c.Kind))],
      DailyLimits = DailyLimit ? rules.DailyLimits : new Dictionary<DayOfWeek, int>(),
      DailyLimitChanges = DailyLimit ? rules.DailyLimitChanges : new Dictionary<DateOnly, int>(),
      Action = rules.Action is ParentAction.Lock && !ParentLock ? null : rules.Action,
    };
  }
}

/// <summary>A Windows account, with the child and the followed device it belongs to.</summary>
/// <param name="Account">The Windows account, by its security identifier, which survives a new name.</param>
/// <param name="Child">The child in Family Link.</param>
/// <param name="FollowedDevice">The child's device whose rules the PC applies.</param>
internal sealed record Assignment(Named Account, Named Child, Named FollowedDevice)
{
  public Enforcement Enforce { get; init; } = new();
}

/// <summary>What the parent has set up, kept in a file that can also be changed by hand.</summary>
internal sealed record Settings
{
  private const int LongestInterval = 24 * 60;

  private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
  {
    WriteIndented = true,
    // Names stay readable. The file is never part of a web page.
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    // A typing mistake must not quietly switch something off, or on.
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    NumberHandling = JsonNumberHandling.Strict,
  };

  public int ReadEveryMinutes { get; init; } = 5;

  public BrowserKind Browser { get; init; } = BrowserKind.Edge;

  public IReadOnlyList<Assignment> Assignments { get; init; } = [];

  /// <returns>The settings in the file, or new ones when there is none yet.</returns>
  /// <exception cref="SettingsException">The file cannot be read, or does not make sense.</exception>
  public static Settings Load(string path)
  {
    try
    {
      if (!File.Exists(path))
      {
        return new();
      }
      var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Format) ?? throw new JsonException("The file is empty.");
      settings.Check();
      return settings;
    }
    catch (Exception e) when (e is JsonException or SettingsException or IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The settings in {path} cannot be used: {e.Message}", e);
    }
  }

  /// <exception cref="SettingsException">The file cannot be written.</exception>
  public void Save(string path)
  {
    Check();
    var temporary = path + ".new";
    try
    {
      // Replacing the file at once means that it is never half written.
      File.WriteAllText(temporary, JsonSerializer.Serialize(this, Format));
      File.Move(temporary, path, overwrite: true);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The settings cannot be saved in {path}: {e.Message}", e);
    }
  }

  private void Check()
  {
    if (ReadEveryMinutes is < 1 or > LongestInterval)
    {
      throw new SettingsException($"readEveryMinutes has to be 1 to {LongestInterval}.");
    }
    if (Assignments.GroupBy(a => a.Account.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
    {
      throw new SettingsException($"the Windows account {twice.First().Account.Name} is in there more than once.");
    }
  }
}
