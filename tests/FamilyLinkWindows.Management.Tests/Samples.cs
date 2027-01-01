using FamilyLink.Core;
using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows.Tests;

/// <summary>What several tests use.</summary>
internal static class Samples
{
  public static readonly TimeZoneInfo Zagreb = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zagreb");

  /// <summary>Everything comes from Family Link, except school time, which is off.</summary>
  public static readonly Assignment AnasPhone = Follow("S-1-5-21-1-1-1-1001", "kid", new("child-ana", "Ana"), new("ana-phone", "Phone 1"));

  /// <inheritdoc cref="AnasPhone"/>
  public static readonly Assignment IvosPhone = Follow("S-1-5-21-1-1-1-1002", "ivo", new("child-ivo", "Ivo"), new("ivo-phone", "Phone 3"));

  /// <summary>Without Family Link: bedtime from 21:30 to 07:00, and two hours on every day.</summary>
  public static readonly Assignment OnPc = new Assignment(AnasPhone.Account).WithOnPc(RuleKind.Bedtime, "daily 21:30-07:00").WithOnPc(RuleKind.DailyLimit, "daily 2h");

  private static Assignment Follow(string id, string name, Named child, Named device) =>
    RuleChanges.Follow(new(new(id, name)), new(child, device), usesEverything: true).WithSource(RuleKind.SchoolTime, Source.Off);

  /// <summary>Bedtime on every day from 21:30 to 07:00, and school time from 08:00 to 13:00.</summary>
  public static readonly ScreenTimeRules Weekly = new()
  {
    BedtimeOn = true,
    SchoolTimeOn = true,
    Windows = [.. Enum.GetValues<DayOfWeek>().SelectMany(d => new WeeklyWindow[]
    {
      new(ScheduleKind.Bedtime, d, new(21, 30), new(7, 0)), new(ScheduleKind.SchoolTime, d, new(8, 0), new(13, 0)),
    })],
  };

  // Friday 25 December 2026
  public static DateTimeOffset At(int hour, int minute = 0, int day = 25) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(1));
}

internal sealed class FakeLog : ILogger
{
  public List<(LogLevel Level, string Text)> Lines { get; } = [];

  public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
  public bool IsEnabled(LogLevel logLevel) => true;
  public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
    Lines.Add((logLevel, formatter(state, exception)));
}
