using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FamilyLinkWindows;

/// <summary>
/// A week in words, such as <c>mon-fri 21:00-07:00, sat-sun 22:30-08:00</c>. <c>--setup</c> and the settings use the same
/// ones, so they are only read and written here.
/// </summary>
internal static partial class WeekText
{
  /// <summary>A week in which no day has anything.</summary>
  public const string None = "none";

  public const string HoursExample = "mon-fri 21:00-07:00, sat-sun 22:30-08:00";
  public const string AmountsExample = "mon-fri 2h, sat-sun 3h 30m";
  private const string EveryDay = "daily";
  private static readonly TimeSpan WholeDay = TimeSpan.FromDays(1);
  private static readonly IReadOnlyList<DayOfWeek> AllDays = Week<int>.AllDays;

  public static string Write(Week<Hours> week) => Write(week, h => string.Create(CultureInfo.InvariantCulture, $"{h.From:HH:mm}-{h.To:HH:mm}"));

  public static string Write(Week<TimeSpan> week) => Write(week, TimeInput.Write);

  /// <exception cref="SettingsException">Something in it is not understood. The message says what.</exception>
  public static Week<Hours> ReadHours(string text) => Read(text, ReadHoursOfDay, "hours", HoursExample);

  /// <inheritdoc cref="ReadHours"/>
  public static Week<TimeSpan> ReadAmounts(string text) => Read(text, ReadAmount, "time", AmountsExample);

  private static string Write<T>(Week<T> week, Func<T, string> write) where T : struct
  {
    if (week.IsEmpty)
    {
      return None;
    }
    T? At(int index) => week[AllDays[(index + AllDays.Count) % AllDays.Count]];
    bool IsSame(int index) => At(index) is { } value && value.Equals(At(index - 1));
    if (Enumerable.Range(0, AllDays.Count).All(IsSame))
    {
      return $"{EveryDay} {write(At(0)!.Value)}";
    }
    // Nights before school, for example, are from Sunday to Thursday, which has to stay one range.
    var start = 0;
    while (IsSame(start))
    {
      start--;
    }
    List<string> parts = [];
    for (var index = start; index < start + AllDays.Count;)
    {
      var first = index++;
      while (index < start + AllDays.Count && IsSame(index))
      {
        index++;
      }
      if (At(first) is { } value)
      {
        parts.Add($"{Name(first)}{(index - first > 1 ? $"-{Name(index - 1)}" : "")} {write(value)}");
      }
    }
    return string.Join(", ", parts);

    static string Name(int index) => AllDays[(index + AllDays.Count) % AllDays.Count].ToString()[..3].ToLowerInvariant();
  }

  private static Week<T> Read<T>(string text, Func<string, T> read, string what, string example) where T : struct
  {
    var line = Dash().Replace(text.Trim().ToLowerInvariant(), "-");
    if (line == None)
    {
      return Week<T>.Empty;
    }
    // Without the separators, as a slip of the finger must not delete a week.
    var parts = line.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    if (parts.Length == 0)
    {
      throw new SettingsException($"Enter days with their {what}, such as {example}, or {None}.");
    }
    var week = Week<T>.Empty;
    List<DayOfWeek> days = [];
    foreach (var part in parts)
    {
      var words = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
      var names = words.TakeWhile(w => char.IsLetter(w[0])).ToList();
      days.AddRange(names.SelectMany(ReadDays));
      // Several days can share what comes after the last one, as in "mon, wed 2h".
      if (names.Count == words.Length)
      {
        continue;
      }
      var value = string.Join(' ', words.Skip(names.Count));
      if (days.Count == 0)
      {
        throw new SettingsException($"Name the days before \"{value}\", such as {EveryDay} {value}.");
      }
      var given = read(value);
      foreach (var day in days)
      {
        week = week[day] is null ? week.With(day, given) : throw new SettingsException($"{day} is named more than once.");
      }
      days.Clear();
    }
    return days.Count == 0 ? week : throw new SettingsException($"The {what} for {days[^1]} {(what == "hours" ? "are" : "is")} missing. Enter days with their {what}, such as {example}.");
  }

  private static IEnumerable<DayOfWeek> ReadDays(string text)
  {
    if (text == EveryDay)
    {
      return AllDays;
    }
    var ends = text.Split('-').Select(name => Enumerable.Range(0, AllDays.Count)
      .Where(i => name.Length >= 3 && AllDays[i].ToString().StartsWith(name, StringComparison.OrdinalIgnoreCase)).Cast<int?>().FirstOrDefault()).ToList();
    if (ends.Count > 2 || ends.Contains(null))
    {
      throw new SettingsException($"\"{text}\" is not a weekday. Use mon, tue, wed, thu, fri, sat and sun, a range such as mon-fri, or {EveryDay}.");
    }
    var (first, last) = (ends[0]!.Value, ends[^1]!.Value);
    return Enumerable.Range(first, (last - first + AllDays.Count) % AllDays.Count + 1).Select(i => AllDays[i % AllDays.Count]);
  }

  private static Hours ReadHoursOfDay(string text)
  {
    var match = HoursOfDay().Match(text);
    if (!match.Success || Time("from") is not { } from || Time("to") is not { } to)
    {
      throw new SettingsException($"\"{text}\" is not understood. Enter hours such as 21:00-07:00.");
    }
    return from != to ? new(from, to) : throw new SettingsException($"\"{text}\" begins and ends at the same time.");

    TimeOnly? Time(string end)
    {
      int Number(string part) => match.Groups[part] is { Success: true } found ? int.Parse(found.Value, CultureInfo.InvariantCulture) : 0;
      var (hour, minute) = (Number($"{end}Hour"), Number($"{end}Minute"));
      // People also write midnight as 24:00.
      return hour == 24 && minute == 0 ? TimeOnly.MinValue : hour < 24 && minute < 60 ? new(hour, minute) : null;
    }
  }

  private static TimeSpan ReadAmount(string text) => TimeInput.Parse(text, WholeDay, isNoneAllowed: true)
    ?? throw new SettingsException($"\"{text}\" is not understood. Enter a time such as 45m, 2h or 1h 30m, up to 24h.");

  [GeneratedRegex(@"\s*[-\u2013\u2014]\s*")]
  private static partial Regex Dash();

  [GeneratedRegex("^(?<fromHour>[0-9]{1,2})(?::(?<fromMinute>[0-9]{2}))?-(?<toHour>[0-9]{1,2})(?::(?<toMinute>[0-9]{2}))?$")]
  private static partial Regex HoursOfDay();

  /// <summary>Keeps a week as its words, which a parent can also read and change in the file.</summary>
  internal sealed class Converter<T>(Func<string, Week<T>> read, Func<Week<T>, string> write) : JsonConverter<Week<T>> where T : struct
  {
    public override Week<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
      reader.TokenType == JsonTokenType.String ? read(reader.GetString()!) : throw new JsonException($"The days have to be a text, such as \"{None}\".");

    public override void Write(Utf8JsonWriter writer, Week<T> value, JsonSerializerOptions options) => writer.WriteStringValue(write(value));
  }
}
