using FamilyLink.Core;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <param name="IsRefused">Whether it cannot be done at all.</param>
/// <param name="Text">What to tell or to ask the parent first.</param>
internal sealed record Objection(bool IsRefused, string Text);

/// <summary>
/// Everything that the parent's app does when it may change something, apart from its window. Each change is saved at once,
/// and accounts are named by their security identifiers, as the settings can change while the window is open.
/// </summary>
/// <param name="data">The directories of the installed program.</param>
/// <param name="reader">The installed reader.</param>
/// <param name="accounts">The Windows accounts to choose from.</param>
/// <param name="time">The clock that decides what applies now.</param>
/// <param name="ownAccount">The security identifier of whoever is at the PC, who must not be locked out.</param>
internal sealed class ParentControl(DataDirectory data, InstalledReader reader, IWindowsAccounts accounts, TimeProvider time, string? ownAccount)
{
  /// <exception cref="SettingsException">The settings cannot be used.</exception>
  public Settings Load() => Settings.Load(data.SettingsFile);

  public ParentState FindState() => reader.FindParentState(Load());

  /// <returns>What went wrong, or <see langword="null"/>. More time can still be given then.</returns>
  public string? EnsureRunning() => reader.EnsureRunning();

  /// <returns>The children to choose from, or <see langword="null"/> before the first sign-in.</returns>
  public IReadOnlyList<Child>? FindChildren() => reader.FindChildren();

  /// <summary>The Windows accounts that are not set up yet.</summary>
  public IReadOnlyList<WindowsAccount> FindFreeAccounts()
  {
    var settings = Load();
    return [.. accounts.List().Where(a => settings.Find(a.Id) is null)];
  }

  private void Change(string accountId, Func<Assignment, Assignment> change) => reader.ChangeForDecider(s => s.With(accountId, change));

  /// <returns>Until when the account could be used with that much extra time, or <see langword="null"/> when there is nothing to put off.</returns>
  public DateTimeOffset? FindExtraTimeEnd(string accountId, TimeSpan amount) => PlanExtraTime(accountId, amount)?.Until;

  /// <returns>Whether it was given, which it is not when nothing locks the account within a day.</returns>
  public bool GiveExtraTime(string accountId, TimeSpan amount)
  {
    // Planned again, as the button can have been there for a while.
    if (PlanExtraTime(accountId, amount) is not { } extra)
    {
      return false;
    }
    Change(accountId, a => a with { ExtraTime = extra });
    return true;
  }

  private ExtraTime? PlanExtraTime(string accountId, TimeSpan amount)
  {
    var settings = Load();
    if (settings.Find(accountId) is not { Enabled: true } assignment)
    {
      return null;
    }
    var now = time.GetUtcNow();
    var state = reader.FindState(settings, assignment);
    return ParentActions.CanPutOff(state, now) ? ParentActions.PlanExtraTime(state, amount, now) : null;
  }

  public Objection? FindObjectionToEndExtraTime(string accountId)
  {
    var settings = Load();
    return settings.Find(accountId) is { } assignment && !reader.FindState(settings, assignment with { ExtraTime = null }).IsAllowed
      ? new(IsRefused: false, $"This locks {assignment.Account.Name} right now. End the extra time?")
      : null;
  }

  public void EndExtraTime(string accountId) => Change(accountId, a => a with { ExtraTime = null });

  /// <summary>Disabling the rules always works. Enabling them can lock somebody out.</summary>
  public Objection? FindObjectionToEnable(string accountId)
  {
    var settings = Load();
    if (settings.Find(accountId) is not { } assignment)
    {
      return null;
    }
    var name = assignment.Account.Name;
    if (ParentActions.IsSame(accountId, ownAccount))
    {
      return new(IsRefused: true, $"You are using {name} yourself, so the rules cannot be enabled for it. Do this from the account of a parent.");
    }
    var isNew = !reader.IsWelcomed(assignment);
    var locks = !reader.FindState(settings, assignment).IsAllowed;
    return !isNew && !locks ? null : new(IsRefused: false, string.Join("\n\n", new[]
    {
      isNew ? $"With the screen time rules enabled, {name} only gets to the sign-in screen when they do not allow using the PC. Programs stay open." : null,
      isNew ? $"Afterwards, sign in as {name} once. When Windows asks whether \"{Texts.AppName}\" may send urgent notifications, allow it, as the warnings do not show up during a full-screen game otherwise." : null,
      locks ? $"This locks {name} right now." : null,
      $"Enable the screen time rules for {name}?",
    }.OfType<string>()));
  }

  public void SetEnabled(string accountId, bool isEnabled)
  {
    if (isEnabled && ParentActions.IsSame(accountId, ownAccount))
    {
      throw new SettingsException("The rules cannot be enabled for the account that you are using yourself.");
    }
    Change(accountId, a => a with { Enabled = isEnabled });
  }

  /// <summary>A standard account is safer, as an administrator can remove the program.</summary>
  public static Objection? FindObjectionToAdd(WindowsAccount account) => account.IsAdministrator
    ? new(IsRefused: false, $"{account.Name} is an administrator, so the child can remove this program or switch it off. A standard account is safer. Windows can change it under Settings > Accounts > Other users.\n\nUse it anyway?")
    : null;

  /// <summary>Adds an account, with its rules disabled. The reader starts again, which can take a while.</summary>
  /// <param name="account">The account of the child.</param>
  /// <param name="device">The device to follow.</param>
  /// <param name="usesEverything">Whether every rule comes from there. Otherwise, all of them are set on the PC.</param>
  /// <param name="timeZone">The time zone of the hours, which a parent has to confirm once.</param>
  public void Add(WindowsAccount account, Followed device, bool usesEverything, TimeZoneInfo timeZone) => reader.Change(s =>
    s.Add(RuleChanges.Follow(new(new(account.Id, account.Name)), device, usesEverything)) with { TimeZone = timeZone.Id });

  /// <returns>What to ask before an account follows a device, or <see langword="null"/> when it takes something from Family Link already.</returns>
  public Objection? FindQuestionToFollow(string accountId) =>
    Load().Find(accountId) is { TakesFromFamilyLink: false } assignment ? new(IsRefused: false, RuleChanges.UseEverythingQuestion(assignment.Account.Name)) : null;

  /// <inheritdoc cref="Add"/>
  public void Follow(string accountId, Followed device, bool usesEverything) => reader.Change(s => s.With(accountId, a => RuleChanges.Follow(a, device, usesEverything)));

  public void Remove(string accountId) => reader.Change(s => s.Remove(accountId));

  /// <returns>When the grace period ends or has ended, or <see langword="null"/> when none runs, or it is unlimited.</returns>
  public DateTimeOffset? FindGraceEnd() => Load() is { Assignments.Count: > 0, TimeZone: not null } settings ? reader.FindGraceEnd(settings) : null;

  public void KeepRulesLonger(TimeSpan amount)
  {
    if (FindGraceEnd() is { } end)
    {
      var until = ParentActions.PlanGraceEnd(end, amount, time.GetUtcNow());
      reader.ChangeForDecider(s => s with { GracePeriod = s.GracePeriod with { ExtendedUntil = until } });
    }
  }

  /// <exception cref="SettingsException">Something in the form cannot be used. Nothing is changed then.</exception>
  public void Save(SettingsForm form)
  {
    // The hours in the last known rules belong to a time zone, so only this needs another read.
    if (Load().UseFamilyLink && form.ApplyTo(Load()).TimeZone != Load().TimeZone)
    {
      reader.Change(form.ApplyTo);
    }
    else
    {
      reader.ChangeForDecider(form.ApplyTo);
    }
  }

  /// <summary>The accounts that can get the parent's app, and whether they do.</summary>
  public IReadOnlyList<(WindowsAccount Account, bool IsParent)> FindParents()
  {
    var settings = Load();
    return [.. FindFreeAccounts().Select(a => (a, settings.Parents?.Any(p => ParentActions.IsSame(p.Id, a.Id)) == true))];
  }

  /// <summary>Whether no account gets the app, for example after a parent has installed it from the account of a child.</summary>
  public bool HasNoParent => Load().Parents is not { Count: > 0 };

  public void SetParent(WindowsAccount account, bool isParent) => reader.ChangeForDecider(s => s.SetParent(new(account.Id, account.Name), isParent));

  /// <summary>Each browser has a sign-in of its own, so this usually needs a new one.</summary>
  public void SetBrowser(BrowserKind browser) => reader.Change(s => s with { Browser = browser });

  /// <summary>Opens the window to sign in to Google, and waits until it is closed. The old sign-in is gone afterwards.</summary>
  /// <exception cref="FamilyLinkException">It did not work.</exception>
  public Task SignInAsync(CancellationToken cancellationToken) => reader.SignInAsync(startOver: true, cancellationToken);
}
