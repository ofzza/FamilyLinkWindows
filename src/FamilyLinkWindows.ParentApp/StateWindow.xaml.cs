using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ParentApp;

/// <summary>Shows the state of the PC to a parent, without any special rights. Every button needs the approval of Windows, and says so with a shield.</summary>
internal sealed partial class StateWindow : Window
{
  private sealed record Card(FrameworkElement Root, AccountView View, Button Change);

  private readonly Dictionary<string, Card> _cards = new(StringComparer.OrdinalIgnoreCase);
  private readonly Button _signIn;

  /// <summary>A parent wants to change something: the page of the window for changes, and the account.</summary>
  public event Action<string, string?>? ChangeRequested;

  public StateWindow()
  {
    InitializeComponent();
    Title = ParentTexts.AppName;
    Icon = Look.Icon;
    _signIn = Button("Sign in to Google", Pages.Google, null);
    Buttons.Children.Add(_signIn);
    Buttons.Children.Add(Button("Settings", Pages.Settings, null));
    Buttons.Children.Add(Button("Add an account", Pages.Children, null));
  }

  public void Show(ParentState state, DateTimeOffset now)
  {
    var problem = state.Problem is { NeedsParent: true } needed ? needed : null;
    Look.Set(Problem, problem is null ? null : ParentTexts.NeedsParent(problem));
    Look.Set(Reading, problem is null ? ParentTexts.Reading(state, now) : null);
    Look.Set(Nothing, state.Accounts.Count == 0 ? "No Windows account of a child is set up yet. First sign in to Google, and then add the account." : null);
    _signIn.Visibility = Look.If(state.Accounts.Count == 0 || problem is { NeedsSignIn: true });
    foreach (var gone in _cards.Keys.Where(id => !state.Accounts.Any(a => ParentActions.IsSame(a.Id, id))).ToList())
    {
      Accounts.Children.Remove(_cards[gone].Root);
      _cards.Remove(gone);
    }
    foreach (var account in state.Accounts)
    {
      if (!_cards.TryGetValue(account.Id, out var card))
      {
        card = _cards[account.Id] = Create(account.Id);
        Accounts.Children.Add(card.Root);
      }
      card.View.Show(account, now);
      card.Change.Content = Shielded(account.IsEnabled ? "Extra time and rules" : "Enable the rules");
    }
  }

  private Card Create(string account)
  {
    var view = new AccountView();
    var button = Button("", Pages.Children, account);
    button.Margin = new(0, 12, 0, 0);
    var border = new Border { Style = (Style)FindResource("Card"), Child = new StackPanel { Children = { view, button } } };
    return new(border, view, button);
  }

  private Button Button(string text, string page, string? account)
  {
    var button = new Button
    {
      Margin = new(0, 0, 8, 0),
      HorizontalAlignment = HorizontalAlignment.Left,
      Content = Shielded(text),
    };
    button.Click += (_, _) => ChangeRequested?.Invoke(page, account);
    return button;
  }

  /// <summary>Windows marks everything with a shield that asks for approval.</summary>
  private static StackPanel Shielded(string text) => new()
  {
    Orientation = Orientation.Horizontal,
    Children =
    {
      new TextBlock { Text = "\uEA18", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) },
      new TextBlock { Text = text },
    },
  };
}
