using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ParentApp;

/// <summary>
/// The window for changes. It stays approved until it is closed, and every change is saved at once. Whatever takes longer
/// happens next to it, and nothing else can be changed meanwhile.
/// </summary>
internal sealed partial class ManageWindow : Window
{
  private readonly ParentControl _control;
  private readonly ChildrenPage _children;
  private readonly SettingsPage _settings;
  private readonly GooglePage _google;
  private CancellationTokenSource? _work;
  private bool _closes;

  /// <param name="control">Does what the window offers.</param>
  /// <param name="browsers">The browsers that are installed.</param>
  /// <param name="page">Which page to begin with.</param>
  /// <param name="account">Which account to show first.</param>
  public ManageWindow(ParentControl control, IReadOnlyList<BrowserKind> browsers, string page, string? account)
  {
    _control = control;
    InitializeComponent();
    Title = ParentTexts.AppName;
    Icon = Look.Icon;
    _children = new(this, control, account);
    _settings = new(this, control);
    _google = new(this, control, browsers);
    (ChildrenTab.Content, SettingsTab.Content, GoogleTab.Content) = (_children, _settings, _google);
    Show(page);
    Cancel.Click += (_, _) => _work?.Cancel();
    Say(null);
    RefreshAll();
    var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    timer.Tick += (_, _) => Refresh();
    Loaded += async (_, _) =>
    {
      timer.Start();
      // Somebody can have closed a terminal during a sign-in, which leaves the reader stopped.
      await Do("Looking at the reader...", _ => _control.EnsureRunning() is { } problem ? throw new SettingsException(problem) : Task.CompletedTask);
    };
    Closed += (_, _) => timer.Stop();
  }

  public void Show(string page) => Tabs.SelectedItem = page switch { Pages.Settings => SettingsTab, Pages.Google => GoogleTab, _ => ChildrenTab };

  /// <summary>Leads to where a parent chooses who gets the app.</summary>
  public void ShowParents()
  {
    Show(Pages.Settings);
    // The page only gets its size once it is shown.
    Dispatcher.InvokeAsync(_settings.ShowParents, DispatcherPriority.Loaded);
  }

  /// <summary>Does something that is over at once.</summary>
  public void Do(Action work, string? done = null)
  {
    try
    {
      work();
      Say(done);
    }
    catch (Exception e) when (IsExpected(e))
    {
      Say(e.Message);
    }
    RefreshAll();
  }

  /// <summary>Does something that takes longer. Nothing else can be changed until it is done.</summary>
  /// <param name="text">What to say meanwhile.</param>
  /// <param name="work">What to do, on another thread.</param>
  /// <param name="done">What to say afterwards.</param>
  /// <param name="canCancel">Whether the parent can stop it.</param>
  public async Task Do(string text, Func<CancellationToken, Task> work, string? done = null, bool canCancel = false)
  {
    if (_work is not null)
    {
      return;
    }
    using var source = _work = new();
    Tabs.IsEnabled = false;
    Say(text, canCancel);
    try
    {
      await Task.Run(() => work(source.Token));
      Say(done);
    }
    catch (Exception e) when (IsExpected(e) || e is OperationCanceledException)
    {
      Say(e is OperationCanceledException ? "It was cancelled." : e.Message);
    }
    finally
    {
      _work = null;
      Tabs.IsEnabled = true;
    }
    if (_closes)
    {
      Close();
      return;
    }
    RefreshAll();
  }

  /// <summary>Problems with the files, with a service, or with Windows itself. Everything else is a mistake in the program.</summary>
  private static bool IsExpected(Exception e) =>
    e is SettingsException or FamilyLinkException or System.IO.IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException or System.ServiceProcess.TimeoutException;

  /// <returns>Whether the parent agrees. An objection that refuses only explains why.</returns>
  public bool Agrees(Objection? objection)
  {
    if (objection is null)
    {
      return true;
    }
    var answer = MessageBox.Show(this, objection.Text, ParentTexts.AppName, objection.IsRefused ? MessageBoxButton.OK : MessageBoxButton.YesNo,
      objection.IsRefused ? MessageBoxImage.Information : MessageBoxImage.Question, objection.IsRefused ? MessageBoxResult.OK : MessageBoxResult.No);
    return !objection.IsRefused && answer == MessageBoxResult.Yes;
  }

  private void Say(string? text, bool canCancel = false)
  {
    Look.Set(Status, text);
    Cancel.Visibility = Look.If(canCancel);
    StatusBar.Visibility = Look.If(text is not null);
  }

  /// <summary>What changes by itself, such as the time that is left.</summary>
  private void Refresh()
  {
    if (_work is not null)
    {
      return;
    }
    try
    {
      var state = _control.FindState();
      _children.Show(state);
      _google.Show(state);
    }
    catch (Exception e) when (IsExpected(e))
    {
      Say(e.Message);
    }
  }

  /// <summary>Also what only changes when somebody does something, and must not be replaced while a parent types.</summary>
  private void RefreshAll()
  {
    Refresh();
    try
    {
      _children.Load();
      _settings.Load();
      _google.Load();
    }
    catch (Exception e) when (IsExpected(e))
    {
      Say(e.Message);
    }
  }

  /// <summary>Closing it during a sign-in ends that first, as the reader would stay stopped otherwise.</summary>
  protected override void OnClosing(CancelEventArgs e)
  {
    if (_work is { } work)
    {
      e.Cancel = true;
      _closes = true;
      Say("Finishing...");
      work.Cancel();
    }
    base.OnClosing(e);
  }
}
