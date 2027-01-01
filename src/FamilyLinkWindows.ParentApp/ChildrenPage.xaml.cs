using System.Windows;
using System.Windows.Controls;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ParentApp;

/// <summary>Everything about the Windows accounts of children.</summary>
internal sealed partial class ChildrenPage : UserControl
{
  private sealed record Choice(WindowsAccount Account)
  {
    public string Text => Account.Name
      + (Account.FullName is null || Account.FullName == Account.Name ? "" : $" ({Account.FullName})")
      + (Account.IsAdministrator ? ", an administrator" : "");
  }

  private readonly ManageWindow _window;
  private readonly ParentControl _control;
  private readonly Dictionary<string, AccountCard> _cards = new(StringComparer.OrdinalIgnoreCase);
  private string? _first;

  /// <param name="first">The account that the parent came for.</param>
  public ChildrenPage(ManageWindow window, ParentControl control, string? first)
  {
    (_window, _control, _first) = (window, control, first);
    InitializeComponent();
    GraceHour.Click += (_, _) => KeepLonger(TimeSpan.FromHours(1));
    GraceDay.Click += (_, _) => KeepLonger(TimeSpan.FromDays(1));
    GraceWeek.Click += (_, _) => KeepLonger(TimeSpan.FromDays(7));
    GraceSignIn.Click += (_, _) => _window.Show(Pages.Google);
    GoToParents.Click += (_, _) => _window.ShowParents();
    GoToGoogle.Click += (_, _) => _window.Show(Pages.Google);
    Add.Click += async (_, _) => await AddAsync();
    Zone.ItemsSource = TimeZoneInfo.GetSystemTimeZones();
    Zone.SelectedItem = TimeZoneInfo.GetSystemTimeZones().FirstOrDefault(z => z.Id == TimeZoneInfo.Local.Id);
  }

  public void Show(ParentState state)
  {
    var now = DateTimeOffset.Now;
    foreach (var gone in _cards.Keys.Where(id => !state.Accounts.Any(a => ParentActions.IsSame(a.Id, id))).ToList())
    {
      Accounts.Children.Remove(_cards[gone]);
      _cards.Remove(gone);
    }
    foreach (var account in state.Accounts)
    {
      if (!_cards.TryGetValue(account.Id, out var card))
      {
        card = _cards[account.Id] = new(_window, _control, account.Id);
        Accounts.Children.Add(card);
      }
      card.Show(account, now);
    }
    var end = _control.FindGraceEnd();
    Grace.Visibility = Look.If(end is not null);
    Look.Set(GraceReason, state.Problem?.Text);
    GraceSignIn.Visibility = Look.If(state.Problem is { NeedsSignIn: true });
    if (end is { } at)
    {
      GraceText.Text = $"The screen time rules cannot be read. The last known ones {(at > now ? "apply" : "applied")} until {ParentTexts.Clock(at, now, _control.Load().FindTimeZone()!)}.";
    }
  }

  /// <summary>Fills the lists, which would close under the mouse if that happened all the time.</summary>
  public void Load()
  {
    var children = _control.FindChildren();
    var free = _control.FindFreeAccounts();
    var settings = _control.Load();
    foreach (var card in _cards.Values)
    {
      card.Load(settings, children);
    }
    NoParent.Visibility = Look.If(_control.HasNoParent);
    NeedsSignIn.Visibility = Look.If(children is null or { Count: 0 });
    NobodyLeft.Visibility = Look.If(children is { Count: > 0 } && free.Count == 0);
    AddForm.Visibility = Look.If(children is { Count: > 0 } && free.Count > 0);
    TimeZoneForm.Visibility = Look.If(settings.TimeZone is null);
    Account.ItemsSource = free.Select(a => new Choice(a)).ToList();
    Follow.Load(children ?? [], null);
    if (settings.Assignments.Count == 0)
    {
      AddSection.IsExpanded = true;
    }
    if (_first is not null && _cards.TryGetValue(_first, out var first))
    {
      // Only once, and not before the page has its size.
      _first = null;
      Dispatcher.InvokeAsync(first.BringIntoView, System.Windows.Threading.DispatcherPriority.Loaded);
    }
  }

  private void KeepLonger(TimeSpan amount) => _window.Do(() => _control.KeepRulesLonger(amount));

  private async Task AddAsync()
  {
    if (Account.SelectedItem is not Choice { Account: var account } || Follow.Chosen is not { } device)
    {
      _window.Do(() => throw new SettingsException("Choose the Windows account, the child and the device first."));
      return;
    }
    if (!_window.Agrees(ParentControl.FindObjectionToAdd(account)))
    {
      return;
    }
    var usesEverything = _window.Agrees(new(IsRefused: false, RuleChanges.UseEverythingQuestion(account.Name)));
    var timeZone = _control.Load().FindTimeZone() ?? (TimeZoneInfo)Zone.SelectedItem ?? TimeZoneInfo.Local;
    AddSection.IsExpanded = false;
    await _window.Do($"Adding {account.Name}...", _ =>
    {
      _control.Add(account, device, usesEverything, timeZone);
      return Task.CompletedTask;
    }, $"{account.Name} is added. Its rules are read now, and are disabled until you enable them.");
  }
}
