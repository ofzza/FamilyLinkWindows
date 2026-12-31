using FamilyLink.Core;

namespace FamilyLink.Reader;

/// <summary>
/// Turns Google's answers about time limits into rules. What the rules depend on has to be there and make sense.
/// Otherwise nothing is returned at all, as a rule that is quietly left out would look as if there were none.
/// </summary>
/// <remarks>
/// The answers are lists without names. Their format follows the analysis of HAFamilyLink (MIT,
/// https://github.com/noiwid/HAFamilyLink), and what was seen on a real account. The README describes it.
/// </remarks>
internal sealed class TimeLimits
{
  /// <summary>What is known about one of the two weekly schedules.</summary>
  private sealed record Schedule(ScheduleKind Kind, bool On);

  /// <summary>A weekly entry, with the key that changes for one day refer to it by.</summary>
  private sealed record Entry(string Key, WeeklyWindow Window);

  // The daily limit in force today is among the first items of a device. Old copies can follow later.
  private const int TodaysLimitsEnd = 10;

  private readonly TimeZoneInfo _timeZone;
  private readonly DateTimeOffset _now;
  private readonly DateOnly _today;

  /// <summary>The day whose daily limit applies, which begins at an hour that Google names.</summary>
  private DateOnly _limitDay;
  private TimeOnly _limitResetsAt;

  /// <summary>Another daily limit for one day and one device, oldest first. Without minutes, there is none that day.</summary>
  private readonly List<(AnswerPart Row, DateOnly Date, int? Minutes)> _limitChanges = [];

  /// <summary>The weekdays of the weekly limits by their keys, as changes only name the key.</summary>
  private readonly Dictionary<string, DayOfWeek> _limitKeys = new(StringComparer.Ordinal);

  private TimeLimits(DateTimeOffset now, TimeZoneInfo timeZone)
  {
    _timeZone = timeZone;
    _today = DateAt(now);
    _now = now;
  }

  /// <param name="weekly">The answer to <c>timeLimit</c>: the weekly rules of the child, and changes for one day.</param>
  /// <param name="applied">The answer to <c>appliedTimeLimits</c>: what a parent did to each device, and its limit today.</param>
  /// <param name="now">When the answers were read.</param>
  /// <param name="timeZone">The time zone that the hours in the rules are meant in.</param>
  /// <returns>The rules of each device, by its id.</returns>
  public static IReadOnlyDictionary<string, ScreenTimeRules> Read(AnswerPart weekly, AnswerPart applied, DateTimeOffset now, TimeZoneInfo timeZone)
  {
    var reading = new TimeLimits(now, timeZone);
    var rules = reading.ReadWeekly(weekly[1]);
    var result = new Dictionary<string, ScreenTimeRules>(StringComparer.Ordinal);
    foreach (var device in applied[1].Items())
    {
      // The device is named in the parent's last action, or further down.
      var id = device[0][3].IsMissing ? device[25] : device[0][3];
      if (!result.TryAdd(id.Text(), reading.ReadDevice(id.Text(), device, rules)))
      {
        throw id.Unexpected();
      }
    }
    return result;
  }

  private ScreenTimeRules ReadWeekly(AnswerPart data)
  {
    if (data.IsMissing)
    {
      throw data.Unexpected();
    }
    var schedules = ReadSwitches(data);
    List<Entry> entries = [.. data[0][1].Items().Select(row => ReadEntry(row, schedules))];
    foreach (var schedule in schedules.Values)
    {
      // Something that is on needs hours. Google keeps them even for days that are off.
      if (schedule.On && !entries.Exists(e => e.Window.Kind == schedule.Kind))
      {
        throw data[0][1].Unexpected();
      }
    }
    var (limits, resetsAt) = ReadDailyLimits(data[1]);
    _limitResetsAt = resetsAt;
    _limitDay = LimitDayOf(_now);
    return new()
    {
      BedtimeOn = schedules.Values.Any(s => s is { Kind: ScheduleKind.Bedtime, On: true }),
      SchoolTimeOn = schedules.Values.Any(s => s is { Kind: ScheduleKind.SchoolTime, On: true }),
      Windows = [.. entries.Select(e => e.Window)],
      ScheduleChanges = ReadChanges(data, schedules, entries),
      DailyLimits = limits,
      LimitResetsAt = resetsAt,
    };
  }

  /// <summary>
  /// The switches of bedtime and school time, by the id that everything else refers to them by:
  /// <c>[id, 1 = bedtime or 2 = school time, on, [time]]</c>.
  /// </summary>
  private static Dictionary<string, Schedule> ReadSwitches(AnswerPart data)
  {
    var result = new Dictionary<string, Schedule>(StringComparer.Ordinal);
    foreach (var row in data.Lists().Where(r => r.Length == 4 && r[0].IsText && r[0].Text().Length > 30 && r[3].IsList))
    {
      ScheduleKind kind = row[1].Number() switch
      {
        1 => ScheduleKind.Bedtime,
        2 => ScheduleKind.SchoolTime,
        _ => throw row[1].Unexpected(),
      };
      if (result.Values.Any(s => s.Kind == kind) || !result.TryAdd(row[0].Text(), new(kind, row[2].IsOn())))
      {
        throw row.Unexpected();
      }
    }
    return result.Count == Enum.GetValues<ScheduleKind>().Length ? result : throw data[5].Unexpected();
  }

  /// <summary>A weekly entry: <c>[key, weekday, on, [h, m], [h, m], created, changed, id of the switch]</c>.</summary>
  private static Entry ReadEntry(AnswerPart row, Dictionary<string, Schedule> schedules)
  {
    var key = row[0].Text();
    ScheduleKind kind;
    if (!row[7].IsMissing)
    {
      kind = schedules.TryGetValue(row[7].Text(), out var schedule) ? schedule.Kind : throw row[7].Unexpected();
    }
    else
    {
      kind = key.StartsWith("CAEQ", StringComparison.Ordinal) ? ScheduleKind.Bedtime
        : key.StartsWith("CAMQ", StringComparison.Ordinal) ? ScheduleKind.SchoolTime
        : throw row[0].Unexpected();
    }
    return new(key, new(kind, row[1].Weekday(), row[3].Time(), row[4].Time(), row[2].IsOn()));
  }

  /// <summary>
  /// The weekly limits: <c>[[on, [h, m] when the day starts, [[key, weekday, on, minutes, ...], ...]]]</c>.
  /// </summary>
  private (Dictionary<DayOfWeek, int> Limits, TimeOnly ResetsAt) ReadDailyLimits(AnswerPart data)
  {
    var limits = new Dictionary<DayOfWeek, int>();
    var block = data[0];
    if (block.IsMissing)
    {
      return (limits, TimeOnly.MinValue);
    }
    var isOn = block[0].IsOn();
    foreach (var row in block[2].Items())
    {
      var day = row[1].Weekday();
      if (!_limitKeys.TryAdd(row[0].Text(), day))
      {
        throw row[0].Unexpected();
      }
      var minutes = Minutes(row[3]);
      if (row[2].IsOn() && !limits.TryAdd(day, minutes))
      {
        throw row.Unexpected();
      }
    }
    if (isOn && block[2].Items().FirstOrDefault().IsMissing)
    {
      throw block[2].Unexpected();
    }
    return (isOn ? limits : [], block[1].IsMissing ? TimeOnly.MinValue : block[1].Time());
  }

  /// <summary>
  /// Changes to bedtime and school time for one day, oldest first, as the last one counts. Google keeps those of
  /// earlier days too: <c>[id, created, type, ...]</c>.
  /// </summary>
  private List<ScheduleChange> ReadChanges(AnswerPart data, Dictionary<string, Schedule> schedules, List<Entry> entries)
  {
    foreach (var row in data[2].Items())
    {
      if (!IsChange(row))
      {
        throw row.Unexpected();
      }
    }
    // Yesterday's still matter, as last night's bedtime can run until this morning.
    var since = _today.AddDays(-1);
    var changes = new List<ScheduleChange>();
    foreach (var row in data.Lists().Where(IsChange).OrderBy(r => r[1].Number()).Where(r => DateAt(r[1].Moment()) >= since))
    {
      switch (row[2].Number())
      {
        case 9:
          changes.Add(ReadChange(row, schedules, entries));
          break;
        case 8:
          _limitChanges.Add(ReadLimitChange(row));
          break;
        // Locks, unlocks and bonus time, which are read from the device they belong to.
        case 1 or 3 or 4 or 6 or 7 or 10:
          break;
        default:
          throw row[2].Unexpected();
      }
    }
    return changes;
  }

  private static bool IsChange(AnswerPart row) => row.IsList && row[0].IsText && AnswerPart.IsMoment(row[1].TryNumber());

  /// <summary>
  /// The change itself is the only list in its row: <c>[on, [h, m], [h, m], key of the weekly entry]</c>, or
  /// <c>[on, [h, m], [h, m], null, [weekday, id of the switch]]</c>.
  /// </summary>
  private ScheduleChange ReadChange(AnswerPart row, Dictionary<string, Schedule> schedules, List<Entry> entries)
  {
    var change = row.Items().Where(i => i.IsList && i.Length >= 4).ToList() is [var only] ? only : throw row.Unexpected();
    ScheduleKind kind;
    DayOfWeek day;
    if (!change[4].IsMissing)
    {
      day = change[4][0].Weekday();
      kind = schedules.TryGetValue(change[4][1].Text(), out var schedule) ? schedule.Kind : throw change[4][1].Unexpected();
    }
    else
    {
      var key = change[3].Text();
      (kind, day) = entries.Find(e => e.Key == key) is { Window: var window } ? (window.Kind, window.Day)
        : WeekdayKeys.TryGetValue(key, out var bedtimeDay) ? (ScheduleKind.Bedtime, bedtimeDay)
        : throw change[3].Unexpected();
    }
    var isOn = change[0].IsOn();
    TimeOnly? start = change[1].IsMissing ? null : change[1].Time();
    TimeOnly? end = change[2].IsMissing ? null : change[2].Time();
    if (start is null != end is null)
    {
      throw change.Unexpected();
    }
    return new(kind, DateOf(day, DateAt(row[1].Moment())), isOn, start, end);
  }

  /// <summary>
  /// Another daily limit for one day: <c>[id, created, 8, ...]</c>, with <c>[on, minutes, key of the weekly limit]</c> in the
  /// twelfth place, and the device among the texts. Each further change adds another one.
  /// </summary>
  private (AnswerPart Row, DateOnly Date, int? Minutes) ReadLimitChange(AnswerPart row)
  {
    var change = row[11];
    var key = change[2].Text();
    // Newer accounts use other keys than the well-known ones.
    if (!_limitKeys.TryGetValue(key, out var day) && !WeekdayKeys.TryGetValue(key, out day))
    {
      throw change[2].Unexpected();
    }
    var minutes = Minutes(change[1]);
    return (row, DateOf(day, DateAt(row[1].Moment())), change[0].IsOn() ? minutes : null);
  }

  private DateOnly LimitDayOf(DateTimeOffset moment) =>
    TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, _timeZone).DateTime) < _limitResetsAt ? DateAt(moment).AddDays(-1) : DateAt(moment);

  /// <summary>The keys of the weekdays for daily limits, which most accounts also use for bedtime.</summary>
  private static readonly Dictionary<string, DayOfWeek> WeekdayKeys = new(StringComparer.Ordinal)
  {
    ["CAEQAQ"] = DayOfWeek.Monday,
    ["CAEQAg"] = DayOfWeek.Tuesday,
    ["CAEQAw"] = DayOfWeek.Wednesday,
    ["CAEQBA"] = DayOfWeek.Thursday,
    ["CAEQBQ"] = DayOfWeek.Friday,
    ["CAEQBg"] = DayOfWeek.Saturday,
    ["CAEQBw"] = DayOfWeek.Sunday,
  };

  /// <summary>A change only names a weekday. After midnight, that can still be the day before.</summary>
  private static DateOnly DateOf(DayOfWeek day, DateOnly created)
  {
    var first = created.AddDays(-1);
    return first.AddDays(((int)day - (int)first.DayOfWeek + 7) % 7);
  }

  private ScreenTimeRules ReadDevice(string id, AnswerPart device, ScreenTimeRules rules)
  {
    // The newest one of each day counts.
    var changes = _limitChanges.Where(c => c.Date >= _limitDay && c.Row.Items().Any(i => i.IsText && i.Text() == id)).GroupBy(c => c.Date).ToDictionary(g => g.Key, g => g.Last().Minutes);
    int? expected = changes.TryGetValue(_limitDay, out var changed) ? changed
      : rules.DailyLimits.TryGetValue(_limitDay.DayOfWeek, out var weekly) ? weekly
      : null;
    for (var i = 1; i < TodaysLimitsEnd; i++)
    {
      // [key, weekday, on, minutes, created, changed]. Longer ones are entries of a schedule.
      var row = device[i];
      if (!row.IsList || row.Length != 6)
      {
        continue;
      }
      _ = row[0].Text();
      // The device names the limit too. Another one means that something about it was not understood. It can also keep the
      // last one after daily limits were switched off, which then is an old one.
      if (row[1].Weekday() == _limitDay.DayOfWeek && row[2].IsOn() && Minutes(row[3]) != expected
        && (expected is not null || LimitDayOf(row[5].Moment()) == _limitDay))
      {
        throw row.Unexpected();
      }
    }
    return rules with { Action = ReadAction(device[0]), DailyLimitChanges = changes };
  }

  /// <summary>What a parent last did to the device: <c>[id, created, type, device, ...]</c>.</summary>
  private static ParentAction? ReadAction(AnswerPart action)
  {
    if (action.IsMissing)
    {
      return null;
    }
    return action[2].Number() switch
    {
      // 7 keeps the apps that are always allowed.
      1 or 7 => new ParentAction.Lock(action[1].Moment()),
      // 3 is what the app sends when a parent unlocks during bedtime.
      3 or 4 => new ParentAction.Unlock(action[1].Moment()),
      6 => new ParentAction.Bonus(action[1].Moment(), TimeSpan.FromMilliseconds(Duration(action[10][0]))),
      10 => new ParentAction.Bonus(action[1].Moment(), TimeSpan.FromSeconds(Duration(action[13][0][0]))),
      // A daily limit for today, which was read with the other changes.
      8 => null,
      _ => throw action[2].Unexpected(),
    };
  }

  private static long Duration(AnswerPart part) => part.Number() is >= 0 and <= 86_400_000 and var duration ? duration : throw part.Unexpected();

  private static int Minutes(AnswerPart part) => part.Number() is >= 0 and <= 1440 and var minutes ? (int)minutes : throw part.Unexpected();

  private DateOnly DateAt(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, _timeZone).DateTime);
}
