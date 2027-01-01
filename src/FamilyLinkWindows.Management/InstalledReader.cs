using System.Globalization;
using System.Runtime.InteropServices;
using FamilyLink.Core;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>What Windows does with the installed reader. Needs administrator rights.</summary>
internal interface IReaderService
{
  bool IsRunning { get; }

  /// <summary>Whether the other service runs, which decides.</summary>
  bool IsDeciderRunning { get; }

  /// <summary>Returns once it runs.</summary>
  void Start();

  /// <summary>Returns once it has stopped. Does nothing when it does not run.</summary>
  void Stop();

  /// <summary>Tells the service the new password of its user.</summary>
  void SetPassword(string password);

  /// <summary>Opens the window to sign in to Google as the user of the reader, and waits until it is closed.</summary>
  Task SignInAsync(string password, CancellationToken cancellationToken);
}

/// <summary>What <c>--setup</c> needs to know about the installed program, and can only do there.</summary>
internal interface IInstalledProgram
{
  /// <summary>What applies to each account now, as the decider sees it, and how both services are doing.</summary>
  IReadOnlyList<string> Describe(Settings settings);

  /// <summary>What applies to one account now, in one line.</summary>
  string Describe(Settings settings, Assignment assignment);

  /// <returns>What Family Link said last about the device that the account follows, or <see langword="null"/> when it was never read.</returns>
  ScreenTimeRules? FindLastRules(Assignment assignment);

  /// <summary>What applies to the account now, or would if its rules were enabled.</summary>
  ChildState FindState(Settings settings, Assignment assignment);

  /// <summary>Whether the child's app has run in the account before, so that whoever uses it knows about the locks.</summary>
  bool IsWelcomed(Assignment assignment);

  /// <returns>When the last grace period ends or has ended, or <see langword="null"/> when none runs, or it is unlimited.</returns>
  DateTimeOffset? FindGraceEnd(Settings settings);

  /// <summary>How long the account was in use on that day, as the decider has last saved it.</summary>
  ScreenTimeUsage FindUsage(Assignment assignment, DateOnly day);

  /// <summary>Changes what only the decider needs, which notices it by itself. This also works while the reader does not.</summary>
  /// <returns>The changed settings.</returns>
  /// <exception cref="SettingsException">The settings cannot be saved.</exception>
  Settings ChangeForDecider(Func<Settings, Settings> change);
}

/// <summary>
/// Lets <c>--setup</c> work with the installed reader. Only the reader can open the Google sign-in, so everything about
/// Family Link comes from the files that it leaves.
/// </summary>
/// <param name="data">The directories of the reader.</param>
/// <param name="service">Starts and stops the reader.</param>
/// <param name="user">The Windows user of the reader.</param>
/// <param name="time">The clock to wait with.</param>
internal sealed class InstalledReader(DataDirectory data, IReaderService service, IReaderUser user, TimeProvider time) : IFamilyLinkReader, IInstalledProgram
{
  /// <summary>The browser alone can take a while to start on a slow PC.</summary>
  private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(2);

  private readonly LastRules _lastRules = new(data.LastRulesFile);
  private readonly FamilyFile _family = new(data.FamilyFile);
  private readonly DeciderFile _decider = new(data.DeciderFile);

  /// <summary>The last read before the reader was started again, which says nothing about the new settings.</summary>
  private DateTimeOffset? _outdated;

  /// <summary>In one line, how the reader is doing.</summary>
  public string Status(Settings settings)
  {
    if (!settings.UseFamilyLink)
    {
      return "Family Link is not used.";
    }
    if (!service.IsRunning)
    {
      return "The reader is not running. The event log of Windows may say why.";
    }
    if (_lastRules.TryRead() is not { } last || last.At == _outdated)
    {
      return "The reader is running, and has not reported yet.";
    }
    // The time zone of everything else that is shown, which may not be the one of Windows.
    var at = TimeZoneInfo.ConvertTime(last.At, settings.FindTimeZone() ?? TimeZoneInfo.Utc).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    return last.AllFailures.FirstOrDefault() is { } failure ? $"The last read at {at} failed. {failure.Advice}" : $"The last read at {at} worked.";
  }

  public IReadOnlyList<string> Describe(Settings settings)
  {
    return
    [
      .. settings.Assignments.Select(a => $"Now for {a.Account.Name}: {Describe(settings, a)}"),
      Status(settings),
      service.IsDeciderRunning ? "The decider is running." : "The decider is not running. Use --start, or --install when the program is from before it existed.",
    ];
  }

  public string Describe(Settings settings, Assignment assignment) => Decide(Decisions(settings), assignment, _lastRules.TryRead(), time.GetUtcNow()).Text;

  public ScreenTimeRules? FindLastRules(Assignment assignment) => _lastRules.TryRead()?.FindKnown(assignment)?.Rules;

  public ChildState FindState(Settings settings, Assignment assignment) =>
    Decide(Decisions(settings), assignment with { Enabled = true }, _lastRules.TryRead(), time.GetUtcNow()).State;

  public bool IsWelcomed(Assignment assignment) => _decider.IsWelcomed(assignment.Account.Id);

  public ScreenTimeUsage FindUsage(Assignment assignment, DateOnly day) => _decider.Find(assignment.Account.Id, day);

  private Decision Decide(Decisions decisions, Assignment assignment, RulesReport? report, DateTimeOffset now) => decisions.Decide(assignment, report, now,
    decisions.FindLimit(assignment, report?.FindKnown(assignment), now) is var (day, _) ? FindUsage(assignment, day) : null);

  public DateTimeOffset? FindGraceEnd(Settings settings)
  {
    var report = _lastRules.TryRead();
    return settings.Assignments.Max(a => Decisions(settings).FindGraceEnd(a, report, time.GetUtcNow()));
  }

  public Settings ChangeForDecider(Func<Settings, Settings> change) => Settings.Change(data.SettingsFile, change);

  /// <summary>What the parent's app shows, as the decider sees it. The used time can be a minute old, as it is only saved that often.</summary>
  public ParentState FindParentState(Settings settings)
  {
    var now = time.GetUtcNow();
    var report = _lastRules.TryRead();
    var timeZone = settings.FindTimeZone() ?? TimeZoneInfo.Local;
    var decisions = new Decisions(settings, timeZone, DateTimeOffset.MinValue, canLock: true);
    // Right after a start, there is only an old report, which says nothing.
    var isWaiting = report is null || report.At == _outdated;
    var state = ParentStates.Create(settings, report, !isWaiting && decisions.IsSilent(report, now), timeZone, a => Decide(decisions, a, report, now).State);
    return !settings.UseFamilyLink ? state
      : !service.IsRunning ? state with { Problem = NotRunning with { NeedsParent = settings.TakesFromFamilyLink } }
      : isWaiting ? state with { ReadAt = null, Problem = null } : state;
  }

  private static ReadingProblem NotRunning { get; } = new("The reader is not running. The event log of Windows may say why.", NeedsParent: true, NeedsSignIn: false);

  /// <summary>Without extra time for the start, as nobody knows here when the decider has started.</summary>
  private static Decisions Decisions(Settings settings) => new(settings, settings.FindTimeZone()!, DateTimeOffset.MinValue, canLock: true);

  /// <summary>Starts the reader when somebody has stopped it, for example by closing the terminal during a sign-in.</summary>
  /// <returns>What went wrong, or <see langword="null"/>. A parent can still give more time then.</returns>
  public string? EnsureRunning()
  {
    if (service.IsRunning)
    {
      return null;
    }
    try
    {
      Restart();
      return null;
    }
    catch (SettingsException e)
    {
      // No new read will come, so the last one is the best there is.
      _outdated = null;
      return e.Message;
    }
  }

  /// <summary>Changes the settings, and lets the reader use them.</summary>
  /// <returns>The changed settings.</returns>
  /// <exception cref="SettingsException">They cannot be saved, or the reader does not start again.</exception>
  public Settings Change(Func<Settings, Settings> change)
  {
    var changed = Settings.Change(data.SettingsFile, change);
    Restart();
    return changed;
  }

  /// <returns>The children that the reader has found, or <see langword="null"/> when it was never able to read them.</returns>
  public IReadOnlyList<Child>? FindChildren() => _family.Load();

  public async Task<IReadOnlyList<Child>> ListChildrenAsync(CancellationToken cancellationToken = default)
  {
    var last = await WaitForReadAsync(cancellationToken);
    if (last.AllFailures.FirstOrDefault(f => f.Problem == ReadProblem.SignedOut) is { } signedOut)
    {
      throw Exception(signedOut);
    }
    // They rarely change, so an older list is good enough while Family Link cannot be reached.
    return _family.Load() ?? throw (last.AllFailures.FirstOrDefault() is { } failure
      ? Exception(failure)
      : new FamilyLinkException(ReadProblem.NotUnderstood, "The reader has not read the family yet. Try again in a few minutes."));
  }

  public async Task<IReadOnlyDictionary<string, ScreenTimeRules>> ReadRulesAsync(string childId, DateTimeOffset now, TimeZoneInfo timeZone, CancellationToken cancellationToken = default)
  {
    var last = await WaitForReadAsync(cancellationToken);
    // A device that is gone is only missing, as when Family Link is read directly.
    if (last.Failed.FirstOrDefault(f => f.ChildId == childId && f.Failure.Problem is not null)?.Failure is { } failure)
    {
      throw Exception(failure);
    }
    return last.Known.Where(k => k.ChildId == childId && !last.Failed.Any(f => f.AccountId == k.AccountId))
      .DistinctBy(k => k.DeviceId, StringComparer.Ordinal).ToDictionary(k => k.DeviceId, k => k.Known.Rules, StringComparer.Ordinal);
  }

  /// <summary>
  /// Always starts from scratch: opening a window as the user needs its password, which nobody knows. So it gets a new one,
  /// which makes the old sign-in unreadable. Whatever happens, the reader runs again afterwards.
  /// </summary>
  public async Task SignInAsync(bool startOver, CancellationToken cancellationToken = default)
  {
    using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    // Otherwise Ctrl+C would end this program at once, and leave the reader stopped.
    using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, context =>
    {
      context.Cancel = true;
      cancelled.Cancel();
    });
    try
    {
      var id = user.Find() is { IsOurs: true } found ? found.Id : throw new InvalidOperationException($"The Windows user {ReaderAccount.UserName} is missing. Install the program again.");
      try
      {
        service.Stop();
        user.EndProcesses(id);
        var password = ReaderAccount.NewPassword();
        user.SetPassword(password);
        service.SetPassword(password);
        ForgetSignIn();
        await service.SignInAsync(password, cancelled.Token);
        // Before the reader starts again, as it would rest otherwise.
        ChangeForDecider(s => s with { UseFamilyLink = true });
      }
      finally
      {
        try
        {
          user.EndProcesses(id);
        }
        finally
        {
          Restart();
        }
      }
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
      throw new FamilyLinkException(ReadProblem.SignedOut, "The sign-in was cancelled.");
    }
    catch (Exception e) when (e is not (FamilyLinkException or OperationCanceledException))
    {
      throw new FamilyLinkException(ReadProblem.BrowserFailed, $"Signing in did not work: {e.Message}", e);
    }
  }

  /// <summary>Deletes the Google sign-in. Nothing may come from Family Link any more, as the reader rests afterwards.</summary>
  /// <exception cref="SettingsException">It could not be deleted.</exception>
  public void SignOut()
  {
    try
    {
      service.Stop();
      if (user.Find() is { IsOurs: true } found)
      {
        user.EndProcesses(found.Id);
      }
      ForgetSignIn();
    }
    catch (Exception e) when (e is not SettingsException)
    {
      throw new SettingsException($"The Google sign-in could not be deleted: {e.Message}", e);
    }
    finally
    {
      Restart();
    }
  }

  private void ForgetSignIn()
  {
    foreach (var browser in Enum.GetValues<BrowserKind>())
    {
      DataDirectory.DeleteDirectory(data.BrowserProfile(browser));
    }
    // The next account may have other children.
    _family.Delete();
  }

  public ValueTask DisposeAsync() => ValueTask.CompletedTask;

  private void Restart()
  {
    try
    {
      service.Stop();
      _outdated = _lastRules.TryRead()?.At;
      service.Start();
    }
    catch (Exception e)
    {
      throw new SettingsException($"The reader could not be started again: {e.Message}", e);
    }
  }

  /// <summary>Waits for a read with the current settings.</summary>
  private async Task<RulesReport> WaitForReadAsync(CancellationToken cancellationToken)
  {
    var end = time.GetUtcNow() + LongestWait;
    while (true)
    {
      if (_lastRules.TryRead() is { } last && last.At != _outdated)
      {
        return last;
      }
      if (time.GetUtcNow() >= end)
      {
        throw new FamilyLinkException(ReadProblem.BrowserFailed, $"The reader has not reported within {LongestWait.TotalMinutes:0} minutes. The event log of Windows may say why.");
      }
      await Task.Delay(TimeSpan.FromSeconds(1), time, cancellationToken);
    }
  }

  private static FamilyLinkException Exception(ReadFailure failure) => new(failure.Problem ?? ReadProblem.NotUnderstood, failure.Message);
}
