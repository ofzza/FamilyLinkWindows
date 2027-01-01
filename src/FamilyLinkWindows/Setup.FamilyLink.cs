using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <content>Everything about Family Link, which only matters to a parent who uses it.</content>
internal sealed partial class Setup
{
  private IFamilyLinkReader? _reader;

  /// <summary>Who is in the family, or <see langword="null"/> while that is not known.</summary>
  private IReadOnlyList<Child>? _children;

  /// <exception cref="FamilyLinkException">The browser is not installed.</exception>
  private IFamilyLinkReader Reader
  {
    get
    {
      try
      {
        return _reader ??= open(_settings);
      }
      catch (SettingsException e)
      {
        throw new FamilyLinkException(ReadProblem.BrowserFailed, e.Message, e);
      }
    }
  }

  private async Task CloseReaderAsync()
  {
    var reader = _reader;
    (_reader, _children) = (null, null);
    if (reader is not null)
    {
      await reader.DisposeAsync();
    }
  }

  private async Task ShowFamilyLinkAsync()
  {
    List<MenuItem> items = [];
    var others = pc.Browsers.Where(b => b != _settings.Browser).ToList();
    var another = others.Select(b => new MenuItem($"Use {b} instead of {_settings.Browser}", () => ChangeBrowserAsync(b)));
    if (!_settings.UseFamilyLink)
    {
      terminal.WriteLine();
      terminal.WriteLine("With a Google sign-in, rules can also come from a device of the child in Google Family Link, and change from your phone.");
      terminal.WriteLine("Without one, you set every rule on this PC, and nothing is missing.");
      items.Add(new("Sign in to Google", StartUsingAsync));
      items.AddRange(another);
      await ChooseAsync("What do you want to do?", items, "Back");
      return;
    }
    items.Add(new("Sign in to Google again, also with another account", SignInAgainAsync));
    items.AddRange(another);
    items.Add(new("Stop using Family Link", StopUsingAsync));
    await ChooseAsync("What do you want to do about Family Link?", items, "Back");
  }

  private async Task StartUsingAsync()
  {
    if (await SignInAsync(startOver: false) && await FindChildrenAsync() is not null)
    {
      terminal.WriteLine("Family Link can be read. Choose in the menu of an account which device it follows.");
    }
  }

  /// <summary>Reads the family, and lets the parent sign in for as long as that is needed.</summary>
  /// <returns>The children, or <see langword="null"/> when they cannot be read. Everything on the PC can still be changed then.</returns>
  private async Task<IReadOnlyList<Child>?> FindChildrenAsync()
  {
    while (true)
    {
      try
      {
        terminal.WriteLine("Reading Family Link...");
        _children = await Reader.ListChildrenAsync(_cancellationToken);
        if (_children.Count > 0)
        {
          return _children;
        }
        terminal.WriteLine("This Google account supervises no children in Family Link.");
        if (!await SignInAsync(startOver: true))
        {
          break;
        }
      }
      catch (FamilyLinkException e)
      {
        terminal.WriteLine(e.Message);
        if (e.Problem != ReadProblem.SignedOut)
        {
          return null;
        }
        if (!await SignInAsync(startOver: false))
        {
          break;
        }
      }
    }
    // Otherwise the reader would go on trying, for nobody.
    if (_settings.Assignments.All(a => a.Follows is null))
    {
      ChangeForReader(s => s with { UseFamilyLink = false });
      terminal.WriteLine("Family Link is not used.");
    }
    return null;
  }

  private async Task<bool> SignInAsync(bool startOver)
  {
    if (!pc.CanOpenWindow)
    {
      terminal.WriteLine("Signing in to Google needs a window, and none can be opened from here. Run --setup at the PC itself.");
      return false;
    }
    terminal.WriteLine();
    terminal.WriteLine("A browser window opens, only for this program. Sign in to Google as the parent, check that you see your");
    terminal.WriteLine("children, and then close that window.");
    if (!terminal.Confirm("Open it now?", yesByDefault: true))
    {
      return false;
    }
    terminal.WriteLine("Waiting until the window is closed...");
    try
    {
      await Reader.SignInAsync(startOver, _cancellationToken);
      _children = null;
      ChangeForDecider(s => s with { UseFamilyLink = true });
      return true;
    }
    catch (FamilyLinkException e)
    {
      terminal.WriteLine(e.Message);
      return false;
    }
  }

  private async Task SignInAgainAsync()
  {
    terminal.WriteLine("This forgets the current sign-in. What is already set up stays, and only works if the other account");
    terminal.WriteLine("supervises the same children.");
    if (await SignInAsync(startOver: true))
    {
      await FindChildrenAsync();
    }
  }

  private async Task ChangeBrowserAsync(BrowserKind browser)
  {
    await CloseReaderAsync();
    ChangeForReader(s => s with { Browser = browser });
    terminal.WriteLine($"{browser} is used for Family Link from now on.");
    if (_settings.UseFamilyLink)
    {
      // Each browser has a sign-in of its own.
      await FindChildrenAsync();
    }
  }

  private async Task FollowAsync(Assignment assignment)
  {
    if (!_settings.UseFamilyLink)
    {
      terminal.WriteLine();
      terminal.WriteLine("That needs a Google sign-in, which only this program uses.");
      if (!await SignInAsync(startOver: false))
      {
        return;
      }
    }
    if ((_children ?? await FindChildrenAsync()) is not { } children || ChooseDevice(children) is not { } device)
    {
      return;
    }
    var name = assignment.Account.Name;
    var usesEverything = false;
    if (!assignment.TakesFromFamilyLink)
    {
      terminal.WriteLine();
      usesEverything = terminal.Confirm(RuleChanges.UseEverythingQuestion(name), yesByDefault: false);
    }
    ChangeForReader(s => s.With(assignment.Account.Id, a => RuleChanges.Follow(a, device, usesEverything)));
    await ShowFollowedAsync(assignment.Account.Id);
  }

  private Followed? ChooseDevice(IReadOnlyList<Child> children)
  {
    if (terminal.Choose("Which child is it?", children, c => c.Email is null ? c.Name : $"{c.Name} ({c.Email})", "Cancel") is not { } child)
    {
      return null;
    }
    if (child.Devices.Count == 0)
    {
      terminal.WriteLine($"{child.Name} has no device in Family Link that the PC could follow.");
      return null;
    }
    return terminal.Choose($"Which device of {child.Name} should the PC follow?", child.Devices, d => d.Name, "Cancel") is { } device
      ? new(new(child.Id, child.Name), new(device.Id, device.Name))
      : null;
  }

  /// <summary>Shows at once whether the device can be read, and what applies with it.</summary>
  private async Task ShowFollowedAsync(string accountId)
  {
    var changed = _settings.Find(accountId)!;
    terminal.WriteLine("Saved. This is what applies now:");
    var now = time.GetUtcNow();
    var timeZone = _settings.FindTimeZone()!;
    var rules = new RulesTracker(_settings with { Assignments = [changed] }, Reader, timeZone);
    await rules.ReadAsync(now, _cancellationToken);
    var read = rules.Known.GetValueOrDefault(changed);
    var decisions = new Decisions(_settings, timeZone, now, canLock: installed is not null);
    var decision = decisions.Decide(changed, read, rules.Failures.GetValueOrDefault(changed), now,
      decisions.FindLimit(changed, read, now) is var (day, _) ? installed?.FindUsage(changed, day) : null);
    terminal.WriteLine($"{TimeZoneInfo.ConvertTime(now, timeZone):HH:mm}  {changed.Account.Name} follows {changed.Follows!.Device.Name}: {decision.Text}");
  }

  /// <summary>What Family Link said last. By hand, there may be no file with it, so it is read once more.</summary>
  private async Task<ScreenTimeRules?> ReadLastRulesAsync(Assignment assignment)
  {
    if (installed is not null || assignment.Follows is not { } follows)
    {
      return FindLastRules(assignment);
    }
    try
    {
      terminal.WriteLine("Reading Family Link...");
      var rules = await Reader.ReadRulesAsync(follows.Child.Id, time.GetUtcNow(), _settings.FindTimeZone()!, _cancellationToken);
      return rules.GetValueOrDefault(follows.Device.Id);
    }
    catch (FamilyLinkException e)
    {
      terminal.WriteLine(e.Message);
      return null;
    }
  }

  private async Task StopFollowing(Assignment assignment)
  {
    terminal.WriteLine();
    terminal.WriteLine("Everything that comes from Family Link moves to this PC, as it was there last. The Google sign-in stays.");
    var last = await ReadLastRulesAsync(assignment);
    SayWhatIsUnknown(assignment, last);
    var kept = ChooseHours(assignment, last);
    if (terminal.Confirm($"Stop following {assignment.Follows!.Device.Name} for {assignment.Account.Name}?", yesByDefault: false))
    {
      ChangeForReader(s => s.With(assignment.Account.Id, a => RuleChanges.StopFollowing(a, last, kept.Contains)));
    }
  }

  private async Task StopUsingAsync()
  {
    terminal.WriteLine();
    terminal.WriteLine("This deletes the Google sign-in. Everything that comes from Family Link moves to this PC, as it was there last.");
    Dictionary<string, (ScreenTimeRules? Last, IReadOnlySet<RuleKind> Kept)> answers = new(StringComparer.OrdinalIgnoreCase);
    foreach (var assignment in _settings.Assignments)
    {
      var last = await ReadLastRulesAsync(assignment);
      SayWhatIsUnknown(assignment, last);
      answers[assignment.Account.Id] = (last, ChooseHours(assignment, last));
    }
    if (!terminal.Confirm("Stop using Family Link?", yesByDefault: false))
    {
      return;
    }
    // First the rules, as the PC would otherwise go on without some of them if the rest does not work.
    ChangeForDecider(s => RuleChanges.StopUsingFamilyLink(s,
      a => answers.TryGetValue(a.Account.Id, out var answer) ? answer.Last : null,
      (a, rule) => answers.TryGetValue(a.Account.Id, out var answer) && answer.Kept.Contains(rule)));
    await CloseReaderAsync();
    try
    {
      signOut();
      terminal.WriteLine("Family Link is not used any more, and the Google sign-in is deleted.");
    }
    catch (SettingsException e)
    {
      terminal.WriteLine(e.Message);
    }
  }

  private IReadOnlySet<RuleKind> ChooseHours(Assignment assignment, ScreenTimeRules? last) => Enum.GetValues<RuleKind>().Where(r => KeepsPc(assignment, r, last)).ToHashSet();

  private void SayWhatIsUnknown(Assignment assignment, ScreenTimeRules? last)
  {
    if (last is null && assignment.TakesFromFamilyLink)
    {
      terminal.WriteLine($"Nobody knows what Family Link says for {assignment.Account.Name}, so only what was set on this PC before applies then.");
    }
  }
}
