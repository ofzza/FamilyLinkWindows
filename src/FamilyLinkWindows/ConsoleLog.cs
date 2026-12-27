using System.Globalization;
using Microsoft.Extensions.Logging;

namespace FamilyLinkWindows;

/// <summary>Shows what the services report when they run by hand, with the time in the time zone of the rules.</summary>
internal sealed class ConsoleLog(TextWriter output, TimeProvider time, TimeZoneInfo timeZone) : ILogger
{
  public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

  public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

  public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
  {
    if (IsEnabled(logLevel))
    {
      output.WriteLine($"{TimeZoneInfo.ConvertTime(time.GetUtcNow(), timeZone).ToString("HH:mm", CultureInfo.InvariantCulture)}  {formatter(state, exception)}");
    }
  }
}
