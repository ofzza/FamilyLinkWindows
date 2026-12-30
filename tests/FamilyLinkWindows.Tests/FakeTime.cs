namespace FamilyLinkWindows.Tests;

/// <summary>
/// A clock without waiting: whoever waits for something finds that the time has come. It ends the program at a set time.
/// </summary>
internal sealed class FakeTime(DateTimeOffset now, DateTimeOffset end, CancellationTokenSource stop) : TimeProvider
{
  private DateTimeOffset _now = now;

  public override DateTimeOffset GetUtcNow() => _now;
  public override long TimestampFrequency => TimeSpan.TicksPerSecond;
  public override long GetTimestamp() => _now.UtcTicks;

  public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
  {
    if (_now + dueTime > end)
    {
      stop.Cancel();
      return new Timer();
    }
    _now += dueTime;
    ThreadPool.QueueUserWorkItem(_ => callback(state));
    return new Timer();
  }

  private sealed class Timer : ITimer
  {
    public bool Change(TimeSpan dueTime, TimeSpan period) => true;
    public void Dispose() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
  }
}
