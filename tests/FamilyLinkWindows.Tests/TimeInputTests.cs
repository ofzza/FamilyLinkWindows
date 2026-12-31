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
