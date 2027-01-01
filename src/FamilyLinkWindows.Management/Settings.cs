using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FamilyLink.Core;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>The settings cannot be used. The message says what is wrong, for the parent to read.</summary>
internal sealed class SettingsException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>How many hours the last known rules keep applying when they cannot be read. <see langword="null"/> is unlimited.</summary>
internal sealed record GracePeriodSettings
{
  public const int Longest = 365 * 24;

  /// <summary>While Family Link cannot be reached.</summary>
  public int? OfflineHours { get; init; } = 24;

  /// <summary>When it only works again once a parent does something, such as signing in.</summary>
  public int? NeedsParentHours { get; init; } = 24;

  /// <summary>
  /// How long the reader gets to report after a start, before a grace period that has ended because of its silence locks
  /// the PC. While the reader is broken, every restart gives this much time.
  /// </summary>
  public int ReaderStartMinutes { get; init; } = 2;

  public const int LongestReaderStart = 60;

  /// <summary>A parent has allowed more time, so no grace period ends before this.</summary>
  public DateTimeOffset? ExtendedUntil { get; init; }

  public GracePeriods ToPeriods() => new(Hours(OfflineHours), Hours(NeedsParentHours)) { ExtendedUntil = ExtendedUntil };

  private static TimeSpan? Hours(int? hours) => hours is { } h ? TimeSpan.FromHours(h) : null;
}

/// <summary>How often the decider works, and when the child is told something. Rarely needs a change, so <c>--setup</c> does not ask about it.</summary>
internal sealed record TimingSettings
{
  public const int LongestDecide = 60;
  public const int ShortestCheck = 100;
  public const int LongestCheck = 5000;

  /// <summary>How often to look at the rules and the clock.</summary>
  public int DecideEverySeconds { get; init; } = 5;

  /// <summary>
  /// While an account has to be locked, how often to check whether somebody has signed in again. That person sees the
  /// desktop for about this long.
  /// </summary>
  public int CheckSessionsEveryMilliseconds { get; init; } = 250;

  public const int MostWarnings = 10;
  public const int LongestMinutes = 24 * 60;

  /// <summary>How many minutes before a lock to warn the child. Empty for never.</summary>
  public IReadOnlyList<int> WarnMinutesBefore { get; init; } = WarningTimes.Default.BeforeLock;

  /// <summary>While the rules cannot be read, after how many minutes the child is asked to get a parent, and how often then.</summary>
  public int AskForParentAfterMinutes { get; init; } = WarningTimes.Default.FirstReminder;

  /// <inheritdoc cref="AskForParentAfterMinutes"/>
  public int AskForParentEveryMinutes { get; init; } = WarningTimes.Default.ReminderEvery;

  /// <summary>After how many minutes without a sign of somebody the time stops counting, or <see langword="null"/> for never.</summary>
  public int? PauseAfterMinutes { get; init; } = 5;

  public WarningTimes ToWarningTimes() => new(WarnMinutesBefore, AskForParentAfterMinutes, AskForParentEveryMinutes);
}

/// <summary>What the parent has set up, kept in a file that can also be changed by hand.</summary>
internal sealed record Settings
{
  private const int LongestInterval = 24 * 60;

  /// <summary>It is added to a lock that is up to a day ahead, and is a day long at most.</summary>
  private static readonly TimeSpan LongestExtraTime = TimeSpan.FromDays(2);

  internal static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
  {
    WriteIndented = true,
    // Names stay readable. The file is never part of a web page.
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    Converters =
    {
      new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
      new WeekText.Converter<Hours>(WeekText.ReadHours, WeekText.Write),
      new WeekText.Converter<TimeSpan>(WeekText.ReadAmounts, WeekText.Write),
    },
    // A typing mistake must not quietly switch something off, or on.
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    NumberHandling = JsonNumberHandling.Strict,
  };

  /// <summary>Whether a parent has signed in to Google. Otherwise, the reader rests, and nothing comes from Family Link.</summary>
  public bool UseFamilyLink { get; init; }

  public int ReadEveryMinutes { get; init; } = 5;

  public BrowserKind Browser { get; init; } = BrowserKind.Edge;

  /// <summary>
  /// The time zone that the hours apply in, as Windows calls it, or <see langword="null"/> while nobody has confirmed one.
  /// The one of Windows does not count, as a child can change it.
  /// </summary>
  public string? TimeZone { get; init; }

  /// <summary>
  /// When a day begins for a daily limit that is set on the PC. Not at midnight, as a child who is still up would get a new
  /// limit then. Family Link names an hour of its own.
  /// </summary>
  public TimeOnly DayBegins { get; init; } = new(6, 0);

  public GracePeriodSettings GracePeriod { get; init; } = new();

  public TimingSettings Timing { get; init; } = new();

  public IReadOnlyList<Assignment> Assignments { get; init; } = [];

  /// <summary>
  /// The Windows accounts that get the parent's app, or <see langword="null"/> while nobody has decided that. The next
  /// installation then adds whoever is at the PC.
  /// </summary>
  public IReadOnlyList<Named>? Parents { get; init; }

  /// <summary>Whether it matters for anybody that Family Link can be read.</summary>
  [JsonIgnore]
  public bool TakesFromFamilyLink => Assignments.Any(a => a.TakesFromFamilyLink);

  public Assignment? Find(string accountId) => Assignments.FirstOrDefault(a => ParentActions.IsSame(a.Account.Id, accountId));

  /// <summary>Changes one assignment, if it is still there.</summary>
  public Settings With(string accountId, Func<Assignment, Assignment> change) =>
    this with { Assignments = [.. Assignments.Select(a => ParentActions.IsSame(a.Account.Id, accountId) ? change(a) : a)] };

  /// <summary>Adds an account of a child, which then does not get the parent's app any more.</summary>
  public Settings Add(Assignment assignment) => this with
  {
    Assignments = [.. Remove(assignment.Account.Id).Assignments, assignment],
    Parents = WithoutParent(assignment.Account.Id),
  };

  /// <summary>Gives a Windows account the parent's app, or takes it away. An account of a child never gets it.</summary>
  public Settings SetParent(Named account, bool isParent) =>
    this with { Parents = [.. WithoutParent(account.Id) ?? [], .. isParent && Find(account.Id) is null ? [account] : (Named[])[]] };

  private IReadOnlyList<Named>? WithoutParent(string accountId) => Parents is null ? null : [.. Parents.Where(p => !ParentActions.IsSame(p.Id, accountId))];

  public Settings Remove(string accountId) => this with { Assignments = [.. Assignments.Where(a => !ParentActions.IsSame(a.Account.Id, accountId))] };

  public TimeZoneInfo? FindTimeZone() => TimeZone is null ? null : TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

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
      var text = ReadFile(path);
      var settings = Parse(text) ?? throw new JsonException("The file is empty.");
      settings.Check();
      return settings;
    }
    catch (Exception e) when (e is JsonException or SettingsException or IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The settings in {path} cannot be used: {e.Message}", e);
    }
  }

  private static Settings? Parse(string text)
  {
    try
    {
      return JsonSerializer.Deserialize<Settings>(text, Format);
    }
    catch (JsonException e) when (IsFromBeforeSources(text))
    {
      throw new SettingsException("they are from an older version of this program, which kept them in another way. Delete this file, and set everything up again.", e);
    }
  }

  /// <summary>Whether the rules could only come from Family Link then. Nothing was published yet, so they are not converted.</summary>
  private static bool IsFromBeforeSources(string text)
  {
    try
    {
      return JsonNode.Parse(text)?["assignments"] is JsonArray assignments && assignments.Any(a => a is JsonObject o && (o.ContainsKey("followedDevice") || o.ContainsKey("enforce")));
    }
    catch (Exception e) when (e is JsonException or InvalidOperationException)
    {
      return false;
    }
  }

  /// <summary>
  /// Changes what is in the file now, and not what was there some time ago. <c>--setup</c> and the parent's app can both be
  /// open for hours.
  /// </summary>
  /// <returns>The changed settings.</returns>
  /// <exception cref="SettingsException">The file cannot be used, or the change does not make sense.</exception>
  public static Settings Change(string path, Func<Settings, Settings> change)
  {
    var changed = change(Load(path));
    changed.Save(path);
    return changed;
  }

  /// <exception cref="SettingsException">The file cannot be written.</exception>
  public void Save(string path)
  {
    Check();
    try
    {
      WriteFile(path, this);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The settings cannot be saved in {path}: {e.Message}", e);
    }
  }

  /// <summary>Replaces a file at once, so that it is never half written.</summary>
  internal static void WriteFile<T>(string path, T content)
  {
    var temporary = path + ".new";
    // Never through a link that somebody else has put there.
    File.Delete(temporary);
    File.WriteAllText(temporary, JsonSerializer.Serialize(content, Format));
    for (var attempt = 1; ; attempt++)
    {
      try
      {
        File.Move(temporary, path, overwrite: true);
        return;
      }
      // The reader and --setup look at each other's files, and Windows may refuse to replace one at that moment.
      catch (Exception e) when (attempt < 5 && e is (IOException or UnauthorizedAccessException))
      {
        Thread.Sleep(50);
      }
    }
  }

  /// <summary>Reads a file without keeping others from replacing it.</summary>
  internal static string ReadFile(string path)
  {
    using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
    return reader.ReadToEnd();
  }

  private void Check()
  {
    if (ReadEveryMinutes is < 1 or > LongestInterval)
    {
      throw new SettingsException($"readEveryMinutes has to be 1 to {LongestInterval}.");
    }
    if (TimeZone is not null && !TimeZoneInfo.TryFindSystemTimeZoneById(TimeZone, out _))
    {
      throw new SettingsException($"the time zone {TimeZone} is not known.");
    }
    if (new[] { GracePeriod.OfflineHours, GracePeriod.NeedsParentHours }.Any(h => h is < 0 or > GracePeriodSettings.Longest))
    {
      throw new SettingsException($"the hours of gracePeriod have to be 0 to {GracePeriodSettings.Longest}, or null for unlimited.");
    }
    if (GracePeriod.ReaderStartMinutes is < 0 or > GracePeriodSettings.LongestReaderStart)
    {
      throw new SettingsException($"readerStartMinutes of gracePeriod has to be 0 to {GracePeriodSettings.LongestReaderStart}.");
    }
    if (Timing.DecideEverySeconds is < 1 or > TimingSettings.LongestDecide)
    {
      throw new SettingsException($"decideEverySeconds of timing has to be 1 to {TimingSettings.LongestDecide}.");
    }
    if (Timing.CheckSessionsEveryMilliseconds is < TimingSettings.ShortestCheck or > TimingSettings.LongestCheck)
    {
      throw new SettingsException($"checkSessionsEveryMilliseconds of timing has to be {TimingSettings.ShortestCheck} to {TimingSettings.LongestCheck}.");
    }
    if (Timing.WarnMinutesBefore.Count > TimingSettings.MostWarnings || Timing.WarnMinutesBefore.Any(m => m is < 1 or > TimingSettings.LongestMinutes))
    {
      throw new SettingsException($"warnMinutesBefore of timing has to be a list of up to {TimingSettings.MostWarnings} numbers from 1 to {TimingSettings.LongestMinutes}.");
    }
    if (Timing.AskForParentAfterMinutes is < 0 or > TimingSettings.LongestMinutes || Timing.AskForParentEveryMinutes is < 1 or > TimingSettings.LongestMinutes)
    {
      throw new SettingsException($"askForParentAfterMinutes of timing has to be 0 to {TimingSettings.LongestMinutes}, and askForParentEveryMinutes 1 to {TimingSettings.LongestMinutes}.");
    }
    if (Timing.PauseAfterMinutes is < 1 or > TimingSettings.LongestMinutes)
    {
      throw new SettingsException($"pauseAfterMinutes of timing has to be 1 to {TimingSettings.LongestMinutes}, or null for never.");
    }
    if (Assignments.FirstOrDefault(a => a.ExtraTime is { } extra && (extra.Until <= extra.GivenAt || extra.Until - extra.GivenAt > LongestExtraTime)) is { } wrong)
    {
      throw new SettingsException($"the extraTime of {wrong.Account.Name} has to end after it was given, and within {LongestExtraTime.TotalHours:0} hours.");
    }
    if (Assignments.FirstOrDefault(a => a.TakesFromFamilyLink && (a.Follows is null || !UseFamilyLink)) is { } lost)
    {
      throw new SettingsException($"the Windows account {lost.Account.Name} takes something from Family Link, {(lost.Follows is null ? "but follows no device" : "but useFamilyLink is false")}.");
    }
    if (Assignments.FirstOrDefault(a => a.Bedtime.OnPc.Days.Concat(a.SchoolTime.OnPc.Days).Any(d => d.Value.From == d.Value.To)
      || a.DailyLimit.OnPc.Days.Any(d => d.Value < TimeSpan.Zero || d.Value > TimeSpan.FromDays(1))) is { } impossible)
    {
      throw new SettingsException($"the hours of {impossible.Account.Name} have to begin and end at different times, and a daily limit can be 24 hours at most.");
    }
    if (Assignments.GroupBy(a => a.Account.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
    {
      throw new SettingsException($"the Windows account {twice.First().Account.Name} is in there more than once.");
    }
    if (Parents?.FirstOrDefault(p => Find(p.Id) is not null) is { } both)
    {
      throw new SettingsException($"the Windows account {both.Name} belongs to a child, so it cannot get the parent's app.");
    }
    if (Parents?.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } repeated)
    {
      throw new SettingsException($"the Windows account {repeated.First().Name} is in parents more than once.");
    }
  }
}
