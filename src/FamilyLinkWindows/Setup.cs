using FamilyLink.Reader;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>What <c>--setup</c> has to know about the PC.</summary>
/// <param name="CanOpenWindow">Whether somebody would see a window, which they would not over SSH.</param>
/// <param name="TimeZone">The time zone that Windows uses now.</param>
/// <param name="TimeZones">Every time zone to choose from.</param>
/// <param name="Browsers">The installed browsers that can read Family Link.</param>
/// <param name="OwnAccount">The security identifier of whoever is at the PC, who must not be locked out.</param>
internal sealed record ThisPc(bool CanOpenWindow, TimeZoneInfo TimeZone, IReadOnlyList<TimeZoneInfo> TimeZones, IReadOnlyList<BrowserKind> Browsers, string? OwnAccount = null);

/// <summary>
/// Lets a parent change everything in the terminal. No other window is needed than the one to sign in to Google, and that
/// only for Family Link. Every change is saved at once, so ending it early loses nothing.
/// </summary>
/// <param name="open">Makes what reads Family Link with these settings. Only called when that is needed.</param>
/// <param name="accounts">The Windows accounts to choose from.</param>
/// <param name="change">Changes the settings that are saved now, lets the reader use them, and returns them.</param>
/// <param name="signOut">Deletes the Google sign-in.</param>
/// <param name="pc">The PC.</param>
/// <param name="time">The clock that decides what applies now.</param>
/// <param name="terminal">Where the parent is asked.</param>
/// <param name="installed">The installed program, or <see langword="null"/> when this sets up what runs by hand, which locks nothing.</param>
internal sealed partial class Setup(
  Func<Settings, IFamilyLinkReader> open, IWindowsAccounts accounts, Func<Func<Settings, Settings>, Settings> change, Action signOut, ThisPc pc,
  TimeProvider time, Terminal terminal, IInstalledProgram? installed = null)
{
  private const int MostTimeZones = 20;
  private const string SuggestedTime = "24h";

  private sealed record MenuItem(string Text, Func<Task> Do)
  {
    public MenuItem(string text, Action act) : this(text, () =>
    {
      act();
      return Task.CompletedTask;
    })
    {
    }
  }

  private Settings _settings = new();
  private CancellationToken _cancellationToken;

  /// <returns>Whether at least one Windows account is set up.</returns>
  public async Task<bool> RunAsync(Settings settings, CancellationToken cancellationToken)
  {
    (_settings, _cancellationToken) = (settings, cancellationToken);
    try
    {
      // An expired sign-in is why many a parent comes here, so nobody should have to look for it.
      if (_settings.UseFamilyLink)
      {
        await FindChildrenAsync();
      }
      if (_settings.TimeZone is null)
      {
        ChooseTimeZone();
      }
      if (_settings.Assignments.Count == 0)
      {
        await AddAsync();
      }
      while (await ShowMenuAsync())
      {
      }
    }
    catch (Terminal.EndedException)
    {
      terminal.WriteLine();
    }
    finally
    {
      await CloseReaderAsync();
    }
    return _settings.Assignments.Count > 0;
  }

  /// <summary>Changes what the reader does not need. The decider notices it by itself, and this also works while the reader does not.</summary>
  private void ChangeForDecider(Func<Settings, Settings> how) => _settings = installed is null ? change(how) : installed.ChangeForDecider(how);

  /// <summary>Changes what the reader needs to know, so it starts again.</summary>
  private void ChangeForReader(Func<Settings, Settings> how) => _settings = change(how);

  /// <returns>Whether something was chosen, and not the way back.</returns>
  private async Task<bool> ChooseAsync(string question, IReadOnlyList<MenuItem> items, string none)
  {
    if (terminal.Choose(question, items, i => i.Text, none) is not { } item)
    {
      return false;
    }
    await item.Do();
    return true;
  }

  private async Task<bool> ShowMenuAsync()
  {
    terminal.WriteLine();
    terminal.WriteLine(_settings.Assignments.Count == 0 ? "No Windows account is set up." : "Set up:");
    foreach (var assignment in _settings.Assignments)
    {
      terminal.WriteLine($"  {assignment.Account.Name}{(installed is null ? "" : $": the screen time rules are {(assignment.Enabled ? "enabled" : "disabled")}")}");
    }
    foreach (var line in installed?.Describe(_settings) ?? [])
    {
      terminal.WriteLine($"  {line}");
    }
    List<MenuItem> items = [];
    foreach (var assignment in _settings.Assignments)
    {
      items.Add(new($"Change {assignment.Account.Name}", () => ShowAccountAsync(assignment.Account.Id)));
    }
    if (_settings.Assignments.Count > 0 && installed?.FindGraceEnd(_settings) is { } graceEnd)
    {
      items.Add(new("Keep the last known rules for longer", () => KeepRulesLonger(graceEnd)));
    }
    items.Add(new("Add the Windows account of a child", AddAsync));
    items.Add(new("Change what applies to every account", ShowCommonAsync));
    items.Add(new($"Family Link{(_settings.UseFamilyLink ? "" : ", which is not used")}", ShowFamilyLinkAsync));
    return await ChooseAsync("What do you want to do?", items, "Finish");
  }

  private async Task AddAsync()
  {
    var free = accounts.List().Where(a => _settings.Find(a.Id) is null).ToList();
    if (free.Count == 0)
    {
      terminal.WriteLine("Every Windows account of this PC is already set up.");
      return;
    }
    if (terminal.Choose("Which Windows account does the child use?", free, Describe, "Cancel") is not { } account)
    {
      return;
    }
    if (account.IsAdministrator)
    {
      terminal.WriteLine($"Warning: {account.Name} is an administrator, so the child can remove this program or switch it off.");
      terminal.WriteLine("A standard account is safer. Windows can change it under Settings > Accounts > Other users.");
      if (!terminal.Confirm("Use it anyway?", yesByDefault: false))
      {
        return;
      }
    }
    if (_settings.Parents?.Any(p => ParentActions.IsSame(p.Id, account.Id)) == true)
    {
      terminal.WriteLine($"{account.Name} does not get the parent's app any more, as it belongs to a child now.");
    }
    ChangeForDecider(s => s.Add(new(new(account.Id, account.Name))));
    terminal.WriteLine();
    terminal.WriteLine($"{account.Name} is added. Nothing is restricted yet. Set bedtime, school time and a daily limit, as far as you want them.");
    await ShowAccountAsync(account.Id);
    // Nothing may start to lock by itself, and it is easy to forget. Refusing it is only worth mentioning when somebody asks for it.
    if (installed is not null && _settings.Find(account.Id) is { Enabled: false, HasRules: true } added && !IsOwn(added))
    {
      Enable(added, isAdded: true);
    }
  }

  /// <summary>Everything that is not about one account.</summary>
  private async Task ShowCommonAsync()
  {
    while (true)
    {
      var form = SettingsForm.From(_settings);
      static string Written(string field) => field.Length == 0 ? SettingsForm.None : field;
      List<MenuItem> items =
      [
        new($"Time zone: {_settings.FindTimeZone()!.DisplayName}", ChooseTimeZone),
        new($"When a day begins for a daily limit that is set on this PC: {form.DayBegins}",
          () => ChangeForm("Not at midnight, as a child who is still up would get a new limit then.", form.DayBegins!, (f, text) => f with { DayBegins = text })),
        new($"Hours that the last known rules apply while Family Link cannot be reached: {Written(form.OfflineHours)}",
          () => ChangeForm($"Enter {SettingsForm.None} for unlimited. Only accounts that take something from Family Link need this.", Written(form.OfflineHours), (f, text) => f with { OfflineHours = text })),
        new($"The same while a parent is needed, for example to sign in: {Written(form.NeedsParentHours)}",
          () => ChangeForm($"Enter {SettingsForm.None} for unlimited. Only accounts that take something from Family Link need this.", Written(form.NeedsParentHours), (f, text) => f with { NeedsParentHours = text })),
      ];
      if (installed is not null)
      {
        items.AddRange(
        [
          new($"Minutes before a lock at which a child is warned: {Written(form.WarnMinutesBefore)}",
            () => ChangeForm($"Enter {SettingsForm.None} for never.", Written(form.WarnMinutesBefore), (f, text) => f with { WarnMinutesBefore = text })),
          new($"Minutes without a sign of somebody until the time stops counting: {Written(form.PauseAfterMinutes)}",
            () => ChangeForm($"Enter {SettingsForm.None} for never.", Written(form.PauseAfterMinutes), (f, text) => f with { PauseAfterMinutes = text })),
          new("Who gets the parent's app", ChooseParents),
        ]);
      }
      if (!await ChooseAsync("What do you want to change for every account?", items, "Back"))
      {
        return;
      }
    }
  }

  /// <summary>Changes one field of the form that the parent's app has too, so that both refuse the same.</summary>
  private void ChangeForm(string hint, string current, Func<SettingsForm, string, SettingsForm> with)
  {
    terminal.WriteLine();
    terminal.WriteLine(hint);
    while (true)
    {
      var answer = terminal.Ask($"New value [{current}]: ");
      if (answer.Length == 0)
      {
        return;
      }
      try
      {
        ChangeForDecider(s => with(SettingsForm.From(s), answer).ApplyTo(s));
        return;
      }
      catch (SettingsException e)
      {
        terminal.WriteLine(e.Message);
      }
    }
  }

  /// <summary>Hours alone say nothing about when they are, and a child could move them by changing the time zone of Windows.</summary>
  private void ChooseTimeZone()
  {
    terminal.WriteLine();
    terminal.WriteLine("The hours of the rules apply in one time zone, which stays the same when somebody changes the one of Windows.");
    TimeZoneInfo? chosen = null;
    while (chosen is null)
    {
      terminal.WriteLine($"Windows uses {pc.TimeZone.DisplayName} now.");
      chosen = terminal.Confirm("Is that right?", yesByDefault: true) ? pc.TimeZone : FindTimeZone();
    }
    // The last known rules were read for the old one.
    if (_settings.UseFamilyLink)
    {
      ChangeForReader(s => s with { TimeZone = chosen.Id });
    }
    else
    {
      ChangeForDecider(s => s with { TimeZone = chosen.Id });
    }
  }

  private TimeZoneInfo? FindTimeZone()
  {
    while (true)
    {
      var part = terminal.Ask("A part of its name, such as a city: ");
      var found = pc.TimeZones.Where(z => z.DisplayName.Contains(part, StringComparison.OrdinalIgnoreCase) || z.Id.Contains(part, StringComparison.OrdinalIgnoreCase)).ToList();
      if (found.Count is > 0 and <= MostTimeZones)
      {
        return terminal.Choose("Which one is it?", found, z => z.DisplayName, "None of these");
      }
      terminal.WriteLine(found.Count == 0 ? "No time zone has that in its name. Try another city in the same time zone." : "Too many time zones have that in their name.");
    }
  }

  /// <param name="end">When the grace period ends, or has ended.</param>
  private void KeepRulesLonger(DateTimeOffset end)
  {
    var now = time.GetUtcNow();
    terminal.WriteLine();
    terminal.WriteLine(end > now
      ? $"The last known rules apply until {Clock(end, now)}. What you enter is added to that."
      : $"The last known rules applied until {Clock(end, now)}. What you enter counts from now.");
    while (true)
    {
      var answer = terminal.Ask($"How much longer, such as 15m, 2h or 1h 30m? [{SuggestedTime}] ");
      if (TimeInput.Parse(answer.Length == 0 ? SuggestedTime : answer) is not { } amount)
      {
        terminal.WriteLine($"Enter minutes, hours or both, up to {TimeInput.Longest.TotalHours:0} hours.");
        continue;
      }
      var until = ParentActions.PlanGraceEnd(end, amount, now);
      if (terminal.Confirm($"Let the last known rules apply until {Clock(until, now)}?", yesByDefault: true))
      {
        ChangeForDecider(s => s with { GracePeriod = s.GracePeriod with { ExtendedUntil = until } });
      }
      return;
    }
  }

  /// <summary>The app shows the state to whoever is signed in, so only a parent decides who gets it.</summary>
  private void ChooseParents()
  {
    terminal.WriteLine();
    terminal.WriteLine("The parent's app shows next to the clock what applies to each child, and can change it with administrator rights.");
    while (true)
    {
      bool Has(WindowsAccount account) => _settings.Parents?.Any(p => ParentActions.IsSame(p.Id, account.Id)) == true;
      var others = accounts.List().Where(a => _settings.Find(a.Id) is null).ToList();
      if (terminal.Choose("Which account do you want to change?", others, a => $"{Describe(a)}: {(Has(a) ? "gets it" : "does not get it")}", "Done") is not { } account)
      {
        return;
      }
      var isParent = !Has(account);
      ChangeForDecider(s => s.SetParent(new(account.Id, account.Name), isParent));
    }
  }

  private string Clock(DateTimeOffset moment, DateTimeOffset now) => DecisionText.Clock(moment, now, _settings.FindTimeZone()!);

  private static string Describe(WindowsAccount account) =>
    account.Name
    + (account.FullName is null || account.FullName == account.Name ? "" : $" ({account.FullName})")
    + (account.IsAdministrator ? ", an administrator" : "");

  private bool IsOwn(Assignment assignment) => ParentActions.IsSame(assignment.Account.Id, pc.OwnAccount);
}
