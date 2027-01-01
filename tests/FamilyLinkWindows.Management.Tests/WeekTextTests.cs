namespace FamilyLinkWindows.Tests;

public sealed class WeekTextTests
{
  /// <summary>What is written is the shortest way to say it, and means the same when it is read again.</summary>
  [Theory]
  [InlineData("none", "none")]
  [InlineData("daily 21:00-07:00", "daily 21:00-07:00")]
  [InlineData("Mon-Sun 21:00 - 7:00", "daily 21:00-07:00")]
  [InlineData("mon-fri 21:00-07:00, sat-sun 22:30-08:00", "mon-fri 21:00-07:00, sat-sun 22:30-08:00")]
  // The nights before school, which must not be torn apart at the weekend.
  [InlineData("sun-thu 21-7, fri-sat 22:30-8", "sun-thu 21:00-07:00, fri-sat 22:30-08:00")]
  [InlineData("fri-mon 22:00-08:00", "fri-mon 22:00-08:00")]
  [InlineData("monday, wednesday 20:00-24:00; fri 20:00-00:00", "mon 20:00-00:00, wed 20:00-00:00, fri 20:00-00:00")]
  [InlineData("mon tues 8:05\u201313:00", "mon-tue 08:05-13:00")]
  [InlineData("sun 20:00-07:00, tue 20:00-07:00, mon 20:00-07:00", "sun-tue 20:00-07:00")]
  [InlineData("sat 0:00-23:59", "sat 00:00-23:59")]
  public void Hours_AreReadAndWritten(string text, string expected)
  {
    var week = WeekText.ReadHours(text);

    Assert.Equal(expected, WeekText.Write(week));
    Assert.Equal(week, WeekText.ReadHours(expected));
  }

  [Theory]
  [InlineData("mon-fri 2h, sat-sun 3h 30m", "mon-fri 2h, sat-sun 3h 30m")]
  [InlineData("mon-fri 120, sun 0m", "mon-fri 2h, sun 0m")]
  [InlineData("daily 24h", "daily 24h")]
  [InlineData("wed, sat 90 minutes", "wed 1h 30m, sat 1h 30m")]
  public void Amounts_AreReadAndWritten(string text, string expected)
  {
    var week = WeekText.ReadAmounts(text);

    Assert.Equal(expected, WeekText.Write(week));
    Assert.Equal(week, WeekText.ReadAmounts(expected));
  }

  [Theory]
  [InlineData("", "Enter days with their hours, such as")]
  [InlineData(",", "Enter days with their hours, such as")]
  [InlineData("21:00-07:00", "Name the days before \"21:00-07:00\", such as daily 21:00-07:00.")]
  [InlineData("mnday 21:00-07:00", "\"mnday\" is not a weekday.")]
  [InlineData("mo 21:00-07:00", "\"mo\" is not a weekday.")]
  [InlineData("mon-wed-fri 21:00-07:00", "\"mon-wed-fri\" is not a weekday.")]
  [InlineData("weekend 21:00-07:00", "\"weekend\" is not a weekday.")]
  [InlineData("mon-fri 21:00-07:00, fri 22:00-07:00", "Friday is named more than once.")]
  [InlineData("daily 21:00-07:00, sun 22:00-07:00", "Sunday is named more than once.")]
  [InlineData("mon, mon 21:00-07:00", "Monday is named more than once.")]
  [InlineData("mon-fri 21:00-07:00, sat", "The hours for Saturday are missing.")]
  [InlineData("daily 21:00-21:00", "\"21:00-21:00\" begins and ends at the same time.")]
  [InlineData("daily 0:00-24:00", "\"0:00-24:00\" begins and ends at the same time.")]
  [InlineData("daily 21:00", "\"21:00\" is not understood.")]
  [InlineData("daily 25:00-07:00", "\"25:00-07:00\" is not understood.")]
  [InlineData("daily 24:30-07:00", "\"24:30-07:00\" is not understood.")]
  [InlineData("daily 21:60-07:00", "\"21:60-07:00\" is not understood.")]
  [InlineData("daily 21:00-07:00 or so", "\"21:00-07:00 or so\" is not understood.")]
  [InlineData("daily 2h", "\"2h\" is not understood.")]
  public void HoursThatMakeNoSense_AreRefused_WithWhatIsWrong(string text, string expected) =>
    Assert.StartsWith(expected, Assert.Throws<SettingsException>(() => WeekText.ReadHours(text)).Message, StringComparison.Ordinal);

  [Theory]
  [InlineData("daily 24h 1m", "\"24h 1m\" is not understood.")]
  [InlineData("daily 21:00-07:00", "\"21:00-07:00\" is not understood.")]
  [InlineData("2h", "Name the days before \"2h\", such as daily 2h.")]
  [InlineData("sun", "The time for Sunday is missing.")]
  public void AmountsThatMakeNoSense_AreRefused_WithWhatIsWrong(string text, string expected) =>
    Assert.StartsWith(expected, Assert.Throws<SettingsException>(() => WeekText.ReadAmounts(text)).Message, StringComparison.Ordinal);

  /// <summary>Records with a week in them are compared to find out whether something has changed.</summary>
  [Fact]
  public void TwoWeeksWithTheSameHours_AreEqual()
  {
    var (one, other) = (WeekText.ReadHours("mon-tue 21:00-07:00"), WeekText.ReadHours("tue 21:00-07:00, mon 21:00-07:00"));

    Assert.Equal(one, other);
    Assert.Equal(one.GetHashCode(), other.GetHashCode());
    Assert.NotEqual(one, one.With(DayOfWeek.Sunday, one[DayOfWeek.Monday]));
    Assert.NotEqual(one, one.With(DayOfWeek.Monday, null));
    Assert.True(one.With(DayOfWeek.Monday, null).With(DayOfWeek.Tuesday, null).Equals(Week<Hours>.Empty));
  }
}
