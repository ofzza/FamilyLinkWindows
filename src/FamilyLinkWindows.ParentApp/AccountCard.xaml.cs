using System.Windows.Controls;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ParentApp;

/// <summary>One Windows account with everything that can be changed about it.</summary>
internal sealed partial class AccountCard : UserControl
{
  private readonly ManageWindow _window;
  private readonly ParentControl _control;
  private readonly string _id;
  private readonly Button _switch = new();
  private ParentAccount? _account;

  public AccountCard(ManageWindow window, ParentControl control, string id)
  {
    (_window, _control, _id) = (window, control, id);
    InitializeComponent();
    View.Beside.Content = _switch;
    Quarter.Click += (_, _) => GiveExtraTime(TimeSpan.FromMinutes(15));
    Half.Click += (_, _) => GiveExtraTime(TimeSpan.FromMinutes(30));
    Hour.Click += (_, _) => GiveExtraTime(TimeSpan.FromHours(1));
    TwoHours.Click += (_, _) => GiveExtraTime(TimeSpan.FromHours(2));
    Give.Click += (_, _) => GiveExtraTime(TimeInput.Parse(Amount.Text, ParentActions.LongestExtraTime));
    EndExtra.Click += (_, _) => _window.Do(() =>
    {
      if (_window.Agrees(_control.FindObjectionToEndExtraTime(_id)))
      {
        _control.EndExtraTime(_id);
      }
    });
    _switch.Click += (_, _) => _window.Do(() =>
    {
      var enable = _account?.IsEnabled == false;
      if (!enable || _window.Agrees(_control.FindObjectionToEnable(_id)))
      {
        _control.SetEnabled(_id, enable);
      }
    });
    SaveFollow.Click += async (_, _) =>
    {
      if (Follow.Chosen is { } device)
      {
        var usesEverything = _control.FindQuestionToFollow(_id) is { } question && _window.Agrees(question);
        await _window.Do("Saving, and reading the rules of that device...", Run(() => _control.Follow(_id, device, usesEverything)));
      }
    };
    Remove.Click += async (_, _) =>
    {
      if (_window.Agrees(new(IsRefused: false, $"Remove {_account?.Name}? The Windows account itself stays, and nothing locks it any more.")))
      {
        await _window.Do($"Removing {_account?.Name}...", Run(() => _control.Remove(_id)));
      }
    };
  }

  private static Func<CancellationToken, Task> Run(Action work) => _ =>
  {
    work();
    return Task.CompletedTask;
  };

  public void Show(ParentAccount account, DateTimeOffset now)
  {
    _account = account;
    View.Show(account, now);
    _switch.Content = account.IsEnabled ? "Disable the rules" : "Enable the rules";
    var canPutOff = ParentActions.CanPutOff(account.State, now);
    ExtraTime.Visibility = Look.If(account.IsEnabled);
    (ExtraButtons.Visibility, OtherAmount.Visibility) = (Look.If(canPutOff), Look.If(canPutOff));
    EndExtra.Visibility = Look.If(account.State.ExtraEnds is not null);
    ExtraHint.Text = !canPutOff ? "Nothing locks this account within the next 24 hours."
      : account.State is { IsAllowed: true, LocksAt: { } at } ? $"It is added to {ParentTexts.Clock(at, now)}, when the account would lock."
      : "It counts from now, as the account is locked.";
  }

  public void Load(Settings settings, IReadOnlyList<Child>? children)
  {
    if (settings.Find(_id) is not { } assignment)
    {
      return;
    }
    Follow.Load(children ?? [], assignment);
    // The devices are only known after a read, but removing always works.
    (Follow.Visibility, SaveFollow.Visibility) = (Look.If(children is { Count: > 0 }), Look.If(children is { Count: > 0 }));
  }

  private void GiveExtraTime(TimeSpan? amount) => _window.Do(() =>
  {
    if (amount is not { } given)
    {
      throw new SettingsException("Enter minutes, hours or both, such as 45m, 3h or 1h 30m, up to 24 hours. For longer, disable the rules.");
    }
    if (!_control.GiveExtraTime(_id, given))
    {
      throw new SettingsException("There is nothing to put off any more.");
    }
    Amount.Text = "";
  });
}
