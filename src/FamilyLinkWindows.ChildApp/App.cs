using System.IO;
using System.IO.Pipes;
using System.Windows;
using System.Windows.Threading;
using FamilyLinkWindows.Messages;
using Microsoft.Win32;

namespace FamilyLinkWindows.ChildApp;

/// <summary>Shows what the decider sends, and warns before a lock. Ends with the connection, so that an update can replace it.</summary>
/// <param name="pipe">The name of the connection.</param>
internal sealed class App(string pipe) : Application
{
  private const string OwnKey = @"HKEY_CURRENT_USER\Software\FamilyLinkWindows";
  private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

  private readonly Warnings _warnings = new();
  private readonly TrayIcon _icon = new();
  private StateWindow? _window;
  private ChildState? _state;

  /// <returns>The exit code, 0 when everything can be created.</returns>
  public static int Check()
  {
    var now = DateTimeOffset.Now;
    var state = new ChildState(true, now.AddMinutes(5), LockReason.Bedtime, now, now.AddHours(1));
    var app = new App("") { ThemeMode = Theme };
    app._icon.Show(state, now);
    app._icon.Dispose();
    var window = new StateWindow();
    window.Show(state, now);
    var content = (UIElement)window.Content;
    content.Measure(new(1000, 1000));
    Notifications.Create(Texts.First, "first", now.AddMinutes(1));
    return content.DesiredSize.Height > 0 ? 0 : 1;
  }

  /// <summary>The modern theme is known to fail together with high contrast.</summary>
  private static ThemeMode Theme => SystemParameters.HighContrast ? ThemeMode.None : ThemeMode.System;

  protected override void OnStartup(StartupEventArgs e)
  {
    base.OnStartup(e);
    ThemeMode = Theme;
    ShutdownMode = ShutdownMode.OnExplicitShutdown;
    _icon.Clicked += OpenWindow;
    var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    timer.Tick += (_, _) => Refresh();
    timer.Start();
    _ = ReadAsync();
  }

  protected override void OnExit(ExitEventArgs e)
  {
    // Windows would otherwise show it until somebody moves the mouse over it.
    _icon.Dispose();
    base.OnExit(e);
  }

  private async Task ReadAsync()
  {
    try
    {
      await using var client = new NamedPipeClientStream(".", pipe, PipeDirection.In, PipeOptions.Asynchronous);
      using var tooLong = new CancellationTokenSource(LongestWait);
      await client.ConnectAsync(tooLong.Token);
      using var reader = new StreamReader(client);
      while (await reader.ReadLineAsync() is { } line)
      {
        var isFirst = _state is null;
        _state = ChildState.Parse(line);
        if (isFirst)
        {
          Greet();
        }
        Refresh();
      }
    }
    catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException or System.Text.Json.JsonException)
    {
      // The decider notices that this has ended, and starts it again.
    }
    finally
    {
      // After any other problem too, as it would go on showing an old state.
      Shutdown();
    }
  }

  /// <summary>Once in each account, so that Windows asks about urgent notifications while a parent may be there.</summary>
  private static void Greet()
  {
    const string name = "FirstNotificationShown";
    if (Registry.GetValue(OwnKey, name, null) is null)
    {
      Notifications.Show(Texts.First, "first");
      Registry.SetValue(OwnKey, name, 1);
    }
  }

  private void Refresh()
  {
    if (_state is not { } state)
    {
      return;
    }
    var now = DateTimeOffset.Now;
    if (_warnings.Next(state, now) is { } text)
    {
      Notifications.Show(text, "state", state.LocksAt);
    }
    _icon.Show(state, now);
    _window?.Show(state, now);
  }

  private void OpenWindow()
  {
    if (_window is null)
    {
      _window = new();
      _window.Closed += (_, _) => _window = null;
      Refresh();
      _window.Show();
    }
    _window.Activate();
  }
}
