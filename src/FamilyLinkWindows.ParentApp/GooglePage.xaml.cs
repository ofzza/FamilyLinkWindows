using System.Windows.Controls;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ParentApp;

/// <summary>The connection to Family Link.</summary>
internal sealed partial class GooglePage : UserControl
{
  private readonly ParentControl _control;
  private readonly IReadOnlyList<BrowserKind> _browsers;

  /// <summary>Whether the list is filled, and nobody has chosen anything.</summary>
  private bool _isLoading;

  public GooglePage(ManageWindow window, ParentControl control, IReadOnlyList<BrowserKind> browsers)
  {
    (_control, _browsers) = (control, browsers);
    InitializeComponent();
    SignIn.Click += async (_, _) => await window.Do("Waiting until the browser window is closed...", _control.SignInAsync,
      "The window was closed. Family Link is read now, which takes a moment.", canCancel: true);
    Browser.SelectionChanged += async (_, _) =>
    {
      if (!_isLoading && Browser.SelectedItem is BrowserKind browser)
      {
        await window.Do($"Changing to {browser}...", _ =>
        {
          _control.SetBrowser(browser);
          return Task.CompletedTask;
        }, $"{browser} reads Family Link from now on. Sign in to Google, if it was not used here before.");
      }
    };
  }

  public void Show(ParentState state)
  {
    Reading.Text = ParentTexts.Reading(state, DateTimeOffset.Now);
    var children = _control.FindChildren();
    Look.Set(Family, children is null ? null : $"Children: {string.Join(", ", children.Select(c => $"{c.Name} ({c.Devices.Count} {(c.Devices.Count == 1 ? "device" : "devices")})"))}");
  }

  public void Load()
  {
    var current = _control.Load().Browser;
    _isLoading = true;
    // The current one can have been removed from the PC.
    Browser.ItemsSource = _browsers.Append(current).Distinct().Order().ToList();
    Browser.SelectedItem = current;
    _isLoading = false;
  }
}
