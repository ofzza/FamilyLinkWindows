using System.Windows.Controls;

namespace FamilyLinkWindows.ParentApp;

/// <summary>What applies to every account.</summary>
internal sealed partial class SettingsPage : UserControl
{
  private readonly ManageWindow _window;
  private readonly ParentControl _control;

  /// <summary>What was last filled in. Other changes must not throw away what a parent has typed since.</summary>
  private SettingsForm? _loaded;

  public SettingsPage(ManageWindow window, ParentControl control)
  {
    (_window, _control) = (window, control);
    InitializeComponent();
    Zone.ItemsSource = TimeZoneInfo.GetSystemTimeZones();
    Save.Click += async (_, _) =>
    {
      var form = Form;
      await _window.Do("Saving...", _ =>
      {
        _control.Save(form);
        return Task.CompletedTask;
      }, "The settings are saved.");
    };
  }

  public void ShowParents() => Parents.BringIntoView();

  private SettingsForm Form => new((Zone.SelectedItem as TimeZoneInfo)?.Id, Offline.Text, NeedsParent.Text, Warnings.Text, Pause.Text);

  public void Load()
  {
    var form = SettingsForm.From(_control.Load());
    if (form != _loaded)
    {
      _loaded = form;
      (Offline.Text, NeedsParent.Text, Warnings.Text, Pause.Text) = (form.OfflineHours, form.NeedsParentHours, form.WarnMinutesBefore, form.PauseAfterMinutes);
      Zone.SelectedItem = TimeZoneInfo.GetSystemTimeZones().FirstOrDefault(z => z.Id == form.TimeZone);
    }
    Parents.Children.Clear();
    foreach (var (account, isParent) in _control.FindParents())
    {
      var box = new CheckBox { Content = account.IsAdministrator ? $"{account.Name}, an administrator" : account.Name, IsChecked = isParent };
      box.Click += (_, _) => _window.Do(() => _control.SetParent(account, box.IsChecked == true));
      Parents.Children.Add(box);
    }
  }
}
