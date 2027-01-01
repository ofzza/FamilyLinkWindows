using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FamilyLink.Core;
using FamilyLink.Reader;
using FamilyLinkWindows.ChildApp;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ParentApp;

/// <summary>
/// Creates every window with an invented family, for a test, or draws them into pictures. It works on files in a directory
/// that is deleted afterwards, and not on those of the installed program.
/// </summary>
internal static class Check
{
  /// <summary>Stands in for the service and the user of the reader, which a test must not touch.</summary>
  private sealed class NoReader : IReaderService, IReaderUser
  {
    public bool IsRunning => true;
    public bool IsDeciderRunning => true;
    public void Start() { }
    public void Stop() { }
    void IReaderService.SetPassword(string password) { }
    public Task SignInAsync(string password, CancellationToken cancellationToken) => Task.CompletedTask;
    public ReaderUser? Find() => null;
    public void Create(string password) { }
    public void Enable(string password) { }
    public void Disable() { }
    void IReaderUser.SetPassword(string password) { }
    public void EndProcesses(string id) { }
    public bool TryDelete(string id) => false;
    public void DeleteAtNextStart(string id) { }
    public void DoNotDeleteAtNextStart() { }
    public void AddEventSource() { }
    public void RemoveEventSource() { }
  }

  private sealed class Accounts : IWindowsAccounts
  {
    public IReadOnlyList<WindowsAccount> List() =>
      [new("S-1-5-21-1-1-1-1001", "Ana", null, false), new("S-1-5-21-1-1-1-1002", "Ivo", null, false), new("S-1-5-21-1-1-1-1003", "Guest PC", "Visitors", false), new("S-1-5-21-1-1-1-1000", "Parent", null, true)];
  }

  private static readonly Child[] Family = [new("ana", "Ana", [new("ana-phone", "Phone 1"), new("ana-tablet", "Tablet 2")]) { Email = "ana@example.com" }, new("ivo", "Ivo", [new("ivo-phone", "Phone 3")])];

  /// <param name="folder">Where to put the pictures, or <see langword="null"/> to show nothing at all.</param>
  /// <returns>The exit code, 0 when everything can be created.</returns>
  public static int Run(string? folder)
  {
    var directory = Directory.CreateTempSubdirectory("FamilyLinkWindowsCheck-").FullName;
    try
    {
      var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
      Look.Prepare(app, Look.Theme);
      var works = true;
      foreach (var theme in new[] { ThemeMode.Light, ThemeMode.Dark })
      {
        app.ThemeMode = theme;
        foreach (var (name, create) in Windows(directory))
        {
          works &= Draw(create(), folder is null ? null : Path.Combine(folder, $"{name}-{theme.Value.ToLowerInvariant()}.png"), theme);
        }
      }
      using var icon = new TrayIcon(ParentTexts.AppName);
      icon.Show(ParentTexts.AppName, needsAttention: true);
      new Notifications(ParentAppNames.NotificationId, ParentTexts.AppName, isUrgent: false).Create(ParentTexts.AppName, "state", null);
      // This works differently without a terminal window, and a sign-in needs it.
      System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGINT, _ => { }).Dispose();
      return works ? 0 : 1;
    }
    finally
    {
      Directory.Delete(directory, recursive: true);
    }
  }

  private static IEnumerable<(string Name, Func<Window> Create)> Windows(string directory)
  {
    var now = DateTimeOffset.Now;
    var good = Prepare(Path.Combine(directory, "good"), now, isSetUp: true, null);
    var bad = Prepare(Path.Combine(directory, "bad"), now, isSetUp: true, new(ReadProblem.SignedOut, "The Google sign-in has expired."));
    var nobody = Prepare(Path.Combine(directory, "nobody"), now, isSetUp: true, null);
    nobody.SetParent(new Accounts().List()[^1], isParent: false);
    var empty = Prepare(Path.Combine(directory, "empty"), now, isSetUp: false, new(ReadProblem.SignedOut, "Nobody has signed in to Google yet."));
    BrowserKind[] browsers = [BrowserKind.Edge, BrowserKind.Chrome];
    Func<Window> State(ParentControl control) => () =>
    {
      var window = new StateWindow();
      window.Show(control.FindState(), now);
      return window;
    };
    return
    [
      ("state", State(good)), ("state-problem", State(bad)), ("state-empty", State(empty)),
      ("children", () => new ManageWindow(good, browsers, Pages.Children, null)), ("children-problem", () => new ManageWindow(bad, browsers, Pages.Children, null)),
      ("children-no-parent", () => new ManageWindow(nobody, browsers, Pages.Children, null)),
      ("children-empty", () => new ManageWindow(empty, browsers, Pages.Children, null)),
      ("settings", () => new ManageWindow(good, browsers, Pages.Settings, null)), ("google", () => new ManageWindow(good, browsers, Pages.Google, null)),
      // Everything that is closed at first.
      ("state-open", Opened(State(good))), ("children-open", Opened(() => new ManageWindow(good, browsers, Pages.Children, null) { Height = 1900 })),
    ];
  }

  private static Func<Window> Opened(Func<Window> create) => () =>
  {
    var window = create();
    foreach (var expander in Find(window))
    {
      expander.IsExpanded = true;
    }
    return window;

    static IEnumerable<Expander> Find(DependencyObject parent) => LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>()
      .SelectMany(c => c is Expander e ? Find(c).Prepend(e) : Find(c));
  };

  private static ParentControl Prepare(string directory, DateTimeOffset now, bool isSetUp, ReadFailure? failure)
  {
    Directory.CreateDirectory(directory);
    var data = DataDirectory.OfReader(directory, directory);
    var ana = RuleChanges.Follow(new(new("S-1-5-21-1-1-1-1001", "Ana")), new(new("ana", "Ana"), new("ana-phone", "Phone 1")), usesEverything: true) with { Enabled = true, ExtraTime = new(now.AddMinutes(-10), now.AddMinutes(35)) };
    var ivo = RuleChanges.Follow(new(new("S-1-5-21-1-1-1-1002", "Ivo")), new(new("ivo", "Ivo"), new("ivo-phone", "Phone 3")), usesEverything: true);
    var parent = new Named("S-1-5-21-1-1-1-1000", "Parent");
    var settings = isSetUp ? new Settings { UseFamilyLink = true, TimeZone = TimeZoneInfo.Local.Id, Assignments = [ana, ivo], Parents = [parent] } : new Settings { UseFamilyLink = failure is not null, Parents = [parent] };
    settings.Save(data.SettingsFile);
    var locked = new ScreenTimeRules { Action = new ParentAction.Lock(now.AddHours(-1)) };
    var known = new KnownRules(locked, now.AddMinutes(-3));
    new LastRules(data.LastRulesFile).Save(
      settings.Assignments.ToDictionary(a => a, _ => failure is null ? known : known.Failed(now.AddMinutes(-2), failure.NeedsParent)),
      new(now.AddMinutes(-2), isSetUp ? null : failure, isSetUp && failure is not null ? settings.Assignments.ToDictionary(a => a, _ => failure) : new Dictionary<Assignment, ReadFailure>()));
    if (isSetUp)
    {
      new FamilyFile(data.FamilyFile).Save(Family);
    }
    var none = new NoReader();
    return new(data, new InstalledReader(data, none, none, TimeProvider.System), new Accounts(), TimeProvider.System, parent.Id);
  }

  /// <returns>Whether the window has anything in it.</returns>
  private static bool Draw(Window window, string? file, ThemeMode theme)
  {
    var content = (FrameworkElement)window.Content;
    if (file is null)
    {
      content.Measure(new(1000, 1000));
      content.Arrange(new(0, 0, 1000, 1000));
      content.UpdateLayout();
      window.Close();
      return content.DesiredSize.Height > 0;
    }
    // Far outside of the screen, as controls only get their look in a window that is shown.
    (window.WindowStartupLocation, window.Left, window.Top, window.ShowInTaskbar, window.ShowActivated) = (WindowStartupLocation.Manual, -9000, -9000, false, false);
    window.Show();
    var frame = new DispatcherFrame();
    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
    timer.Tick += (_, _) =>
    {
      timer.Stop();
      frame.Continue = false;
    };
    timer.Start();
    Dispatcher.PushFrame(frame);
    var size = new Size(content.ActualWidth, content.ActualHeight);
    var visual = new DrawingVisual();
    using (var drawing = visual.RenderOpen())
    {
      drawing.DrawRectangle(new SolidColorBrush(theme == ThemeMode.Dark ? Color.FromRgb(32, 32, 32) : Color.FromRgb(243, 243, 243)), null, new(size));
      drawing.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new(size) }, null, new(size));
    }
    var image = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
    image.Render(visual);
    using (var stream = File.Create(file))
    {
      new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } }.Save(stream);
    }
    window.Close();
    return size.Height > 0;
  }
}
