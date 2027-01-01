namespace FamilyLinkWindows.Tests;

public sealed class TimeInputTests
{
  [Theory]
  [InlineData("15", 15)]
  [InlineData("15m", 15)]
  [InlineData("15 min", 15)]
  [InlineData(" 90 minutes ", 90)]
  [InlineData("2h", 120)]
  [InlineData("2 Hours", 120)]
  [InlineData("1h 30m", 90)]
  [InlineData("1h30", 90)]
  [InlineData("8760h", 525600)]
  public void MinutesAndHours_AreUnderstood(string text, int minutes) => Assert.Equal(TimeSpan.FromMinutes(minutes), TimeInput.Parse(text));

  [Fact]
  public void AnotherMaximum_CanBeNamed()
  {
    Assert.Equal(TimeSpan.FromDays(1), TimeInput.Parse("24h", TimeSpan.FromDays(1)));
    Assert.Null(TimeInput.Parse("24h 1m", TimeSpan.FromDays(1)));
  }

  /// <summary>A daily limit can also be no time at all.</summary>
  [Fact]
  public void NoTime_CanBeAllowed()
  {
    Assert.Equal(TimeSpan.Zero, TimeInput.Parse("0m", isNoneAllowed: true));
    Assert.Null(TimeInput.Parse(" ", isNoneAllowed: true));
  }

  [Theory]
  [InlineData(0, "0m")]
  [InlineData(45, "45m")]
  [InlineData(120, "2h")]
  [InlineData(90, "1h 30m")]
  [InlineData(1440, "24h")]
  public void WhatIsWritten_IsUnderstoodAgain(int minutes, string expected)
  {
    Assert.Equal(expected, TimeInput.Write(TimeSpan.FromMinutes(minutes)));
    Assert.Equal(TimeSpan.FromMinutes(minutes), TimeInput.Parse(expected, isNoneAllowed: true));
  }

  [Theory]
  [InlineData("")]
  [InlineData("0")]
  [InlineData("0h 0m")]
  [InlineData("-15")]
  [InlineData("1.5h")]
  [InlineData("15m 1h")]
  [InlineData("2 days")]
  [InlineData("8760h 1m")]
  [InlineData("99999999999")]
  public void AnythingElse_IsRefused(string text) => Assert.Null(TimeInput.Parse(text));
}
