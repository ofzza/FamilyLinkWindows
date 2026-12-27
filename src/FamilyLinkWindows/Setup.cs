using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>
/// Asks the parent in the terminal whom to follow, so that no other window is needed than the one to sign in to
/// Google. Every change is saved at once, so ending it early loses nothing.
/// </summary>
/// <param name="reader">Reads the family from Family Link.</param>
/// <param name="accounts">The Windows accounts to choose from.</param>
/// <param name="save">Saves the settings.</param>
/// <param name="canOpenWindow">Whether somebody would see a window, which they would not over SSH.</param>
/// <param name="time">The clock that decides what applies now.</param>
/// <param name="windowsTimeZone">The time zone that Windows uses now.</param>
/// <param name="timeZones">Every time zone to choose from.</param>
/// <param name="input">What the parent types.</param>
/// <param name="output">What the parent sees.</param>
/// <param name="status">How the installed program is doing, line by line, or <see langword="null"/> when there is none.</param>
internal sealed class Setup(
  IFamilyLinkReader reader, IWindowsAccounts accounts, Action<Settings> save, bool canOpenWindow,
  TimeProvider time, TimeZoneInfo windowsTimeZone, IReadOnlyList<TimeZoneInfo> timeZones, TextReader input, TextWriter output, Func<Settings, IReadOnlyList<string>>? status = null)
{
  private const int MostTimeZones = 20;

  /// <summary>The parent has ended the input, for example with Ctrl+Z.</summary>
  private sealed class EndedException : Exception;

  private sealed record MenuItem(string Text, Func<Task<Settings>> Do);

  /// <returns>Whether at least one Windows account is set up.</returns>
  public async Task<bool> RunAsync(Settings settings, CancellationToken cancellationToken)
  {
    try
    {
      if (await FindChildrenAsync(cancellationToken) is not { } children)
      {
        return false;
      }
      if (settings.TimeZone is null)
      {
        settings = ChooseTimeZone(settings);
      }
      if (settings.Assignments.Count == 0)
      {
        settings = await AddAsync(settings, children, cancellationToken);
      }
      while (true)
      {
        List<MenuItem> choices = [new("Add a Windows account", () => AddAsync(settings, children, cancellationToken))];
        output.WriteLine();
        output.WriteLine(settings.Assignments.Count == 0 ? "No Windows account is set up." : "Set up:");
        foreach (var assignment in settings.Assignments)
        {
          output.WriteLine($"  {assignment.Account.Name} follows {assignment.FollowedDevice.Name} of {assignment.Child.Name}");
          choices.Add(new($"Change whom {assignment.Account.Name} follows", () => ChangeAsync(settings, assignment, children, cancellationToken)));
          choices.Add(new($"Remove {assignment.Account.Name}", () => Task.FromResult(Remove(settings, assignment))));
        }
        output.WriteLine($"  Time zone: {settings.FindTimeZone()!.DisplayName}");
        foreach (var line in status?.Invoke(settings) ?? [])
        {
          output.WriteLine($"  {line}");
        }
        choices.Add(new("Change the time zone", () => Task.FromResult(ChooseTimeZone(settings))));
        choices.Add(new("Sign in with another Google account", async () =>
        {
          children = await SignInAgainAsync(cancellationToken) ?? children;
          return settings;
        }));
        if (Choose("What do you want to do?", choices, c => c.Text, "Finish") is not { } choice)
        {
          return settings.Assignments.Count > 0;
        }
        settings = await choice.Do();
      }
    }
    catch (EndedException)
    {
      output.WriteLine();
      return settings.Assignments.Count > 0;
    }
  }

  /// <summary>Reads the family, and lets the parent sign in for as long as that is needed.</summary>
  private async Task<IReadOnlyList<Child>?> FindChildrenAsync(CancellationToken cancellationToken)
  {
    while (true)
    {
      try
      {
        output.WriteLine("Reading Family Link...");
        var children = await reader.ListChildrenAsync(cancellationToken);
        if (children.Count > 0)
        {
          return children;
        }
        output.WriteLine("This Google account supervises no children in Family Link.");
        if (!await SignInAsync(startOver: true, cancellationToken))
        {
          return null;
        }
      }
      catch (FamilyLinkException e)
      {
        output.WriteLine(e.Message);
        if (e.Problem != ReadProblem.SignedOut || !await SignInAsync(startOver: false, cancellationToken))
        {
          return null;
        }
      }
    }
  }

  private async Task<bool> SignInAsync(bool startOver, CancellationToken cancellationToken)
  {
    if (!canOpenWindow)
    {
      output.WriteLine("Signing in to Google needs a window, and none can be opened from here. Run --setup at the PC itself.");
      return false;
    }
    output.WriteLine();
    output.WriteLine("A browser window opens, only for this program. Sign in to Google as the parent, check that you see your");
    output.WriteLine("children, and then close that window.");
    if (!Confirm("Open it now?", yesByDefault: true))
    {
      return false;
    }
    output.WriteLine("Waiting until the window is closed...");
    try
    {
      await reader.SignInAsync(startOver, cancellationToken);
      return true;
    }
    catch (FamilyLinkException e)
    {
      output.WriteLine(e.Message);
      return false;
    }
  }

  private async Task<IReadOnlyList<Child>?> SignInAgainAsync(CancellationToken cancellationToken)
  {
    output.WriteLine("This forgets the current sign-in. What is already set up stays, and only works if the other account");
    output.WriteLine("supervises the same children.");
    return await SignInAsync(startOver: true, cancellationToken) ? await FindChildrenAsync(cancellationToken) : null;
  }

  /// <summary>Family Link only says hours, and a child could move them by changing the time zone of Windows.</summary>
  private Settings ChooseTimeZone(Settings settings)
  {
    output.WriteLine();
    output.WriteLine("The hours in Family Link apply in one time zone, which stays the same when somebody changes the one of Windows.");
    TimeZoneInfo? chosen = null;
    while (chosen is null)
    {
      output.WriteLine($"Windows uses {windowsTimeZone.DisplayName} now.");
      chosen = Confirm("Is that right?", yesByDefault: true) ? windowsTimeZone : FindTimeZone();
    }
    var changed = settings with { TimeZone = chosen.Id };
    save(changed);
    return changed;
  }

  private TimeZoneInfo? FindTimeZone()
  {
    while (true)
    {
      var part = Ask("A part of its name, such as a city: ");
      var found = timeZones.Where(z => z.DisplayName.Contains(part, StringComparison.OrdinalIgnoreCase) || z.Id.Contains(part, StringComparison.OrdinalIgnoreCase)).ToList();
      if (found.Count is > 0 and <= MostTimeZones)
      {
        return Choose("Which one is it?", found, z => z.DisplayName, "None of these");
      }
      output.WriteLine(found.Count == 0 ? "No time zone has that in its name. Try another city in the same time zone." : "Too many time zones have that in their name.");
    }
  }

  private async Task<Settings> AddAsync(Settings settings, IReadOnlyList<Child> children, CancellationToken cancellationToken)
  {
    var free = accounts.List().Where(a => !settings.Assignments.Any(s => IsSame(s.Account.Id, a.Id))).ToList();
    if (free.Count == 0)
    {
      output.WriteLine("Every Windows account of this PC is already set up.");
      return settings;
    }
    if (Choose("Which Windows account does the child use?", free, Describe, "Cancel") is not { } account)
    {
      return settings;
    }
    if (account.IsAdministrator)
    {
      output.WriteLine($"Warning: {account.Name} is an administrator, so the child can remove this program or switch it off.");
      output.WriteLine("A standard account is safer. Windows can change it under Settings > Accounts > Other users.");
      if (!Confirm("Use it anyway?", yesByDefault: false))
      {
        return settings;
      }
    }
    if (ChooseDevice(children) is not var (child, device))
    {
      return settings;
    }
    var assignment = new Assignment(new(account.Id, account.Name), child, device);
    return await SaveAsync(settings with { Assignments = [.. settings.Assignments, assignment] }, assignment, cancellationToken);
  }

  private async Task<Settings> ChangeAsync(Settings settings, Assignment old, IReadOnlyList<Child> children, CancellationToken cancellationToken)
  {
    if (ChooseDevice(children) is not var (child, device))
    {
      return settings;
    }
    var changed = old with { Child = child, FollowedDevice = device };
    return await SaveAsync(settings with { Assignments = [.. settings.Assignments.Select(a => a == old ? changed : a)] }, changed, cancellationToken);
  }

  private Settings Remove(Settings settings, Assignment assignment)
  {
    if (!Confirm($"Remove {assignment.Account.Name}? The Windows account itself stays.", yesByDefault: false))
    {
      return settings;
    }
    var changed = settings with { Assignments = [.. settings.Assignments.Where(a => a != assignment)] };
    save(changed);
    return changed;
  }

  private (Named Child, Named Device)? ChooseDevice(IReadOnlyList<Child> children)
  {
    if (Choose("Which child is it?", children, c => c.Email is null ? c.Name : $"{c.Name} ({c.Email})", "Cancel") is not { } child)
    {
      return null;
    }
    if (child.Devices.Count == 0)
    {
      output.WriteLine($"{child.Name} has no device in Family Link that the PC could follow.");
      return null;
    }
    return Choose($"Which device of {child.Name} should the PC follow?", child.Devices, d => d.Name, "Cancel") is { } device
      ? (new(child.Id, child.Name), new(device.Id, device.Name))
      : null;
  }

  /// <summary>Saves the change, and shows at once whether it works.</summary>
  private async Task<Settings> SaveAsync(Settings settings, Assignment changed, CancellationToken cancellationToken)
  {
    save(settings);
    output.WriteLine("Saved. This is what applies now:");
    var now = time.GetUtcNow();
    var timeZone = settings.FindTimeZone()!;
    var rules = new RulesTracker(settings with { Assignments = [changed] }, reader, timeZone);
    await rules.ReadAsync(now, cancellationToken);
    var decision = new Decisions(settings, timeZone, now).Decide(rules.Known.GetValueOrDefault(changed), rules.Failures.GetValueOrDefault(changed), changed.Enforce, now);
    output.WriteLine($"{TimeZoneInfo.ConvertTime(now, timeZone):HH:mm}  {changed.Account.Name} follows {changed.FollowedDevice.Name}: {decision.Text}");
    return settings;
  }

  /// <returns>The chosen item, or <see langword="null"/> when the parent chose 0.</returns>
  private T? Choose<T>(string question, IReadOnlyList<T> items, Func<T, string> describe, string none) where T : class
  {
    output.WriteLine();
    output.WriteLine(question);
    foreach (var (index, item) in items.Index())
    {
      output.WriteLine($"  {index + 1}  {describe(item)}");
    }
    output.WriteLine($"  0  {none}");
    while (true)
    {
      if (int.TryParse(Ask("Number: "), out var number) && number >= 0 && number <= items.Count)
      {
        return number == 0 ? null : items[number - 1];
      }
      output.WriteLine($"Enter a number from 0 to {items.Count}.");
    }
  }

  private bool Confirm(string question, bool yesByDefault)
  {
    while (true)
    {
      switch (Ask($"{question} {(yesByDefault ? "[Y/n]" : "[y/N]")} ").ToUpperInvariant())
      {
        case "": return yesByDefault;
        case "Y" or "YES": return true;
        case "N" or "NO": return false;
      }
    }
  }

  private string Ask(string question)
  {
    output.Write(question);
    output.Flush();
    return input.ReadLine()?.Trim() ?? throw new EndedException();
  }

  private static string Describe(WindowsAccount account) =>
    account.Name
    + (account.FullName is null || account.FullName == account.Name ? "" : $" ({account.FullName})")
    + (account.IsAdministrator ? ", an administrator" : "");

  private static bool IsSame(string id, string other) => string.Equals(id, other, StringComparison.OrdinalIgnoreCase);
}
