namespace FamilyLink.Core.Tests;

public sealed class ReaderWatchTests
{
  private static DateTimeOffset At(int hour, int minute = 0, int day = 20) => new(2026, 12, day, hour, minute, 0, TimeSpan.Zero);

  private static readonly ReaderWatch Watch = new(At(12), StartAllowance: TimeSpan.FromMinutes(2), ReadInterval: TimeSpan.FromMinutes(5));

  [Fact]
  public void AfterTheIntervalAndTenMinutes_TheReaderIsSilent()
  {
    Assert.False(Watch.IsSilent(At(13), At(13, 15)));
    Assert.True(Watch.IsSilent(At(13), At(13, 15).AddTicks(1)));
  }

  [Fact]
  public void AfterAStart_ItGetsALittleTime()
  {
    Assert.False(Watch.IsSilent(null, At(12, 2).AddTicks(-1)));
    Assert.True(Watch.IsSilent(null, At(12, 2)));
    Assert.True((Watch with { StartAllowance = TimeSpan.Zero }).IsSilent(null, At(12)));
  }

  /// <summary>A small correction of the clock is normal.</summary>
  [Fact]
  public void ATimeInTheFuture_IsNoSignOfLife()
  {
    Assert.False(Watch.IsSilent(At(13, 1), At(13)));
    Assert.True(Watch.IsSilent(At(13, 2), At(13)));
  }

  [Fact]
  public void TheGracePeriod_StartsAtTheLastSign_AndNeedsAParent()
  {
    var known = new KnownRules(new(), At(12, 50));

    Assert.Same(known, Watch.Judge(known, At(13), At(13, 10)));
    var judged = Watch.Judge(known, At(13), At(14));
    Assert.Equal((At(13), true), (judged.FailingSince, judged.NeedsParent));
    // One that runs already goes on.
    Assert.Equal(At(12, 55), Watch.Judge(known.Failed(At(12, 55), needsParent: false), At(13), At(14)).FailingSince);
  }

  [Fact]
  public void WithoutABelievableSign_TheRulesThemselvesCount()
  {
    Assert.Equal(At(12, 50), Watch.Judge(new(new(), At(12, 50)), null, At(14)).FailingSince);
    Assert.Equal(DateTimeOffset.MinValue, Watch.Judge(new(new(), At(12, day: 22)), At(12, day: 22), At(14)).FailingSince);
  }
}
