using FamilyLink.Core;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <content>The menu of one Windows account.</content>
internal sealed partial class Setup
{
  private const string SuggestedExtraTime = "30m";

  private async Task ShowAccountAsync(string id)
  {
    while (_settings.Find(id) is { } assignment)
    {
      var name = assignment.Account.Name;
      var last = FindLastRules(assignment);
      terminal.WriteLine();
      terminal.WriteLine($"{name}{(installed is null ? "" : $": the screen time rules are {(assignment.Enabled ? "enabled" : "disabled")}")}");
      foreach (var rule in Enum.GetValues<RuleKind>())
      {
        terminal.WriteLine($"  {RuleChanges.Name(rule)}: {Describe(assignment, rule, last)}");
      }
      if (assignment.Follows is { } follows)
      {
        terminal.WriteLine($"  Follows {follows.Device.Name} of {follows.Child.Name} in Family Link. Locks, unlocks and bonus time from there {(assignment.FamilyLinkActions ? "count" : "do not count")}");
      }
      if (DescribeNow(assignment) is { } now)
      {
        terminal.WriteLine($"  Now: {now}");
      }
      // What is needed most comes first.
      List<MenuItem> items = [];
      if (installed is not null)
      {
        AddActions(items, assignment);
      }
      items.AddRange(Enum.GetValues<RuleKind>().Select(rule => new MenuItem(RuleChanges.Name(rule), () => ShowRuleAsync(assignment, rule))));
      if (assignment.Follows is null)
      {
        items.Add(new("Follow a device in Family Link", () => FollowAsync(assignment)));
      }
      else
      {
        items.Add(new("Follow another device in Family Link", () => FollowAsync(assignment)));
        items.Add(new($"{(assignment.FamilyLinkActions ? "Ignore" : "Use")} locks, unlocks and bonus time from Family Link",
          () => ChangeAccount(assignment, a => a with { FamilyLinkActions = !assignment.FamilyLinkActions })));
        items.Add(new("Stop following that device", () => StopFollowing(assignment)));
      }
      items.Add(new($"Remove {name}", () => Remove(assignment)));
      if (!await ChooseAsync($"What do you want to change for {name}?", items, "Back"))
      {
        return;
      }
    }
  }

  /// <summary>Only the files of the installed program have it at hand. Without that, showing a menu would have to open a browser.</summary>
  private ScreenTimeRules? FindLastRules(Assignment assignment) => assignment.Follows is null ? null : installed?.FindLastRules(assignment);

  private static string Describe(Assignment assignment, RuleKind rule, ScreenTimeRules? last) => assignment.SourceOf(rule) switch
  {
    Source.Off => $"off{(assignment.OnPc(rule) is var kept && kept == WeekText.None ? "" : $", with {kept} for when it is on again")}",
    Source.Pc => assignment.OnPc(rule) is var week && week == WeekText.None ? "nothing is set" : week,
    _ when last is null => "from Family Link",
    _ when !RuleChanges.IsOnInFamilyLink(last, rule) => "from Family Link, where it is off",
    _ => $"from Family Link: {RuleChanges.InFamilyLink(last, rule)}",
  };

  /// <summary>By hand, this needs no browser as long as nothing comes from Family Link.</summary>
  private string? DescribeNow(Assignment assignment) =>
    installed is not null ? installed.Describe(_settings, assignment)
    : assignment.TakesFromFamilyLink ? null
    : new Decisions(_settings, _settings.FindTimeZone()!, time.GetUtcNow(), canLock: false).Decide(assignment, null, null, time.GetUtcNow()).Text;

  /// <summary>Saves a change of one account, after a question when it locks somebody out at once.</summary>
  /// <returns>Whether it was saved.</returns>
  private bool ChangeAccount(Assignment assignment, Func<Assignment, Assignment> how)
  {
    if (installed is not null && assignment.Enabled && installed.FindState(_settings, assignment).IsAllowed && !installed.FindState(_settings, how(assignment)).IsAllowed)
    {
      terminal.WriteLine();
      terminal.WriteLine($"This locks {assignment.Account.Name} right now.");
      if (!terminal.Confirm("Change it?", yesByDefault: false))
      {
        return false;
      }
    }
    ChangeForDecider(s => s.With(assignment.Account.Id, how));
    return true;
  }

  private async Task ShowRuleAsync(Assignment assignment, RuleKind rule)
  {
    var source = assignment.SourceOf(rule);
    var week = assignment.OnPc(rule);
    List<MenuItem> items = [];
    if (source == Source.FamilyLink)
    {
      items.Add(new("Set it on this PC instead", () => MoveToPcAsync(assignment, rule)));
    }
    else
    {
      items.Add(new($"Enter the {(rule == RuleKind.DailyLimit ? "time" : "hours")} for each day", () => EnterWeek(assignment, rule)));
    }
    if (source == Source.Off && week != WeekText.None)
    {
      items.Add(new($"Switch it on again, with {week}", () => ChangeAccount(assignment, a => a.WithSource(rule, Source.Pc))));
    }
    if (source == Source.FamilyLink || source == Source.Pc && week != WeekText.None)
    {
      items.Add(new("Switch it off", () => ChangeAccount(assignment, a => a.WithSource(rule, Source.Off))));
    }
    if (source != Source.FamilyLink && assignment.Follows is not null)
    {
      items.Add(new("Take it from Family Link", () => ChangeAccount(assignment, a => a.WithSource(rule, Source.FamilyLink))));
    }
    if (items.Count == 1)
    {
      await items[0].Do();
      return;
    }
    await ChooseAsync($"{RuleChanges.Name(rule)} of {assignment.Account.Name}: {Describe(assignment, rule, FindLastRules(assignment))}", items, "Back");
  }

  private void EnterWeek(Assignment assignment, RuleKind rule)
  {
    var (what, example, shortExample) = rule == RuleKind.DailyLimit ? ("times", WeekText.AmountsExample, "daily 2h") : ("hours", WeekText.HoursExample, "daily 21:00-07:00");
    terminal.WriteLine();
    terminal.WriteLine($"{RuleChanges.Name(rule)} of {assignment.Account.Name}. Enter the days with their {what}, such as {example}, or {shortExample}.");
    terminal.WriteLine(rule == RuleKind.DailyLimit ? "A day that you leave out has no limit." : "A day that you leave out has none. Hours that go past midnight belong to the day on which they begin.");
    while (true)
    {
      var answer = terminal.Ask($"Enter keeps what is set, and {WeekText.None} deletes it. [{assignment.OnPc(rule)}] ");
      if (answer.Length == 0)
      {
        return;
      }
      try
      {
        // Before anything is asked or saved.
        assignment.WithOnPc(rule, answer);
      }
      catch (SettingsException e)
      {
        terminal.WriteLine(e.Message);
        continue;
      }
      ChangeAccount(assignment, a => a.WithOnPc(rule, answer).WithSource(rule, Source.Pc));
      return;
    }
  }

  private async Task MoveToPcAsync(Assignment assignment, RuleKind rule)
  {
    var last = await ReadLastRulesAsync(assignment);
    var keepsPc = KeepsPc(assignment, rule, last);
    if (ChangeAccount(assignment, a => RuleChanges.MoveToPc(a, rule, last, keepsPc)))
    {
      terminal.WriteLine($"{RuleChanges.Name(rule)} is set on this PC now: {_settings.Find(assignment.Account.Id)?.OnPc(rule)}.");
    }
  }

  /// <summary>Only asks when there is something to lose.</summary>
  private bool KeepsPc(Assignment assignment, RuleKind rule, ScreenTimeRules? last)
  {
    if (!RuleChanges.HasOtherHours(assignment, rule, last))
    {
      return false;
    }
    terminal.WriteLine();
    terminal.WriteLine($"{RuleChanges.Name(rule)} of {assignment.Account.Name} was set on this PC before, and differs from Family Link:");
    terminal.WriteLine($"  On this PC: {assignment.OnPc(rule)}");
    terminal.WriteLine($"  In Family Link: {RuleChanges.InFamilyLink(last!, rule)}");
    return !terminal.Confirm("Keep what Family Link says?", yesByDefault: true);
  }

  private void Remove(Assignment assignment)
  {
    if (terminal.Confirm($"Remove {assignment.Account.Name}? The Windows account itself stays.", yesByDefault: false))
    {
      var id = assignment.Account.Id;
      if (assignment.Follows is null)
      {
        ChangeForDecider(s => s.Remove(id));
      }
      else
      {
        ChangeForReader(s => s.Remove(id));
      }
    }
  }

  /// <summary>Adds what can be done at once, and needs the installed program.</summary>
  private void AddActions(List<MenuItem> items, Assignment assignment)
  {
    var name = assignment.Account.Name;
    if (!assignment.Enabled)
    {
      items.Add(new($"Enable the screen time rules for {name}", () => Enable(assignment, isAdded: false)));
      return;
    }
    var state = installed!.FindState(_settings, assignment);
    if (ParentActions.CanPutOff(state, time.GetUtcNow()))
    {
      items.Add(new($"Give {name} {(state.ExtraEnds is null ? "" : "more ")}extra time", () => GiveExtraTime(assignment)));
    }
    if (state.ExtraEnds is not null)
    {
      items.Add(new($"End the extra time of {name}", () => EndExtraTime(assignment)));
    }
    if (ParentActions.CanUnlock(state))
    {
      items.Add(new($"Unlock {name}", () => Unlock(assignment)));
    }
    if (ParentActions.CanLock(state) && !IsOwn(assignment))
    {
      items.Add(new($"Lock {name} until you unlock it", () => Lock(assignment)));
    }
    items.Add(new($"Disable the screen time rules for {name}", () => Disable(assignment)));
  }

  private void Lock(Assignment assignment)
  {
    var now = time.GetUtcNow();
    ChangeForDecider(s => s.With(assignment.Account.Id, a => a with { ParentAction = new ParentAction.Lock(now) }));
    terminal.WriteLine();
    terminal.WriteLine($"{assignment.Account.Name} is locked until you unlock it{(assignment.FamilyLinkActions ? ", here or in Family Link" : "")}.");
  }

  private void Unlock(Assignment assignment)
  {
    var now = time.GetUtcNow();
    ChangeForDecider(s => s.With(assignment.Account.Id, a => a with { ParentAction = new ParentAction.Unlock(now) }));
    terminal.WriteLine();
    terminal.WriteLine($"{assignment.Account.Name} is unlocked. This lifts what locked it now, but not what begins later.");
  }

  private static string DescribeWarnings(string name, IReadOnlyList<int> times)
  {
    var minutes = times.Distinct().OrderDescending().ToList();
    var list = minutes.Count > 1 ? $"{string.Join(", ", minutes.SkipLast(1))} and {minutes[^1]}" : $"{minutes.FirstOrDefault()}";
    return minutes.Count == 0 ? $"{name} is not warned before, as the settings say."
      : $"{name} is warned {list} {(minutes is [1] ? "minute" : "minutes")} before, except when a lock comes without notice, such as yours.";
  }

  /// <param name="assignment">The account.</param>
  /// <param name="isAdded">Whether the account was just added, and nobody has asked for this. Nothing may start to lock by itself.</param>
  private void Enable(Assignment assignment, bool isAdded)
  {
    var name = assignment.Account.Name;
    terminal.WriteLine();
    if (IsOwn(assignment))
    {
      terminal.WriteLine($"You are using {name} yourself, so the rules cannot be enabled for it. Use --setup from the account of a parent.");
      return;
    }
    var isNew = !installed!.IsWelcomed(assignment);
    if (isAdded || isNew)
    {
      terminal.WriteLine($"With the screen time rules enabled, {name} only gets to the sign-in screen when they do not allow using the PC. Programs stay open.");
      terminal.WriteLine(DescribeWarnings(name, _settings.Timing.WarnMinutesBefore));
      terminal.WriteLine("While they are disabled, the event log only says what would happen.");
    }
    var locks = !installed.FindState(_settings, assignment).IsAllowed;
    if (locks)
    {
      terminal.WriteLine($"This would lock {name} right now.");
    }
    if ((isAdded || isNew || locks) && !terminal.Confirm($"Enable the screen time rules for {name}?", yesByDefault: false))
    {
      return;
    }
    ChangeForDecider(s => s.With(assignment.Account.Id, a => a with { Enabled = true }));
    terminal.WriteLine($"The screen time rules are enabled for {name}.");
    if (isNew)
    {
      terminal.WriteLine($"Now sign in as {name} once. When Windows asks whether \"{Texts.AppName}\" may send urgent notifications, allow it,");
      terminal.WriteLine("as the warnings do not show up during a full-screen game otherwise.");
    }
  }

  private void Disable(Assignment assignment)
  {
    ChangeForDecider(s => s.With(assignment.Account.Id, a => a with { Enabled = false }));
    terminal.WriteLine();
    terminal.WriteLine($"The screen time rules are disabled for {assignment.Account.Name} until you enable them again. Nothing locks it, and no time is counted.");
  }

  private void GiveExtraTime(Assignment assignment)
  {
    var name = assignment.Account.Name;
    var now = time.GetUtcNow();
    // Asked again, as the menu can have been open for a while.
    var state = installed!.FindState(_settings, assignment);
    terminal.WriteLine();
    if (!ParentActions.CanPutOff(state, now))
    {
      terminal.WriteLine($"Nothing locks {name} within the next {ParentActions.LongestExtraTime.TotalHours:0} hours anymore.");
      return;
    }
    var from = ParentActions.ExtraTimeStart(state, now);
    terminal.WriteLine($"Nothing locks {name} during extra time, except when you lock it after this.");
    terminal.WriteLine(state.IsAllowed ? $"So far, {name} can use the PC until {Clock(from, now)}. What you enter is added to that." : $"{name} is locked. What you enter counts from now.");
    while (true)
    {
      var answer = terminal.Ask($"How much, such as 15m, 2h or 1h 30m? [{SuggestedExtraTime}] ");
      if (TimeInput.Parse(answer.Length == 0 ? SuggestedExtraTime : answer, ParentActions.LongestExtraTime) is not { } amount)
      {
        terminal.WriteLine($"Enter minutes, hours or both, up to {ParentActions.LongestExtraTime.TotalHours:0} hours. For longer, disable the screen time rules.");
        continue;
      }
      var extra = ParentActions.PlanExtraTime(state, amount, now);
      if (terminal.Confirm($"Let {name} use the PC until {Clock(extra.Until, now)}?", yesByDefault: true))
      {
        ChangeForDecider(s => s.With(assignment.Account.Id, a => a with { ExtraTime = extra }));
      }
      return;
    }
  }

  private void EndExtraTime(Assignment assignment) => ChangeAccount(assignment, a => a with { ExtraTime = null });
}
